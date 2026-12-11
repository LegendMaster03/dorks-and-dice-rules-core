using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>One effective activated-trait profile with its existing
/// canonical source identity. Possession and availability remain separate
/// capability facts, and a closed gate does not delete the resource pool.</summary>
public sealed record NativeCreatureActivatedTrait(string TraitId, NativeCreatureBreathTerms Terms);

internal static class NativeCreatureActivatedTraits
{
    internal static NativeEffectiveCreatureProjection? Compose(NativeCatalogSnapshot catalog,
        JsonElement definition, NativeEffectiveCreatureProjection effective,
        IReadOnlyList<NativeCreatureCapabilityContribution> contributions)
    {
        if (!NativeTraitGrantCatalog.TryReadGrants(definition, out var grants)) return null;
        var direct = grants.Where(g => catalog.TryGetById(g.TraitId, out var trait) &&
            trait.Definition.TryGetProperty("trait", out var payload) &&
            payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("areaDamage", out _))
            .GroupBy(g => g.TraitId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        var rules = contributions.Where(c => c.Rule.Kind == NativeCreatureCapabilityKind.ActivatedTrait)
            .GroupBy(c => c.Rule.TargetId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        if (direct.Count == 0 && rules.Count == 0) return effective;
        var available = new List<NativeCreatureActivatedTrait>();
        var states = (effective.CapabilityStates ?? []).ToList();
        foreach (var id in direct.Keys.Concat(rules.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var gate = rules.GetValueOrDefault(id) ?? [];
            if (gate.Select(c => c.Rule.Available).Distinct().Count() > 1) return null;
            var candidates = direct.GetValueOrDefault(id) ?? [];
            if (candidates.Length > 1) return null;
            // A conditional or unrecognized source is not automatically
            // acquired by opening a progression gate. Other grant routes
            // remain unresolved until their actual owners are integrated.
            bool possessed = candidates.Length == 1 && candidates[0].RequiredTrainingLevel == 0 &&
                candidates[0].RequiredFactIds is not { Count: > 0 };
            var terms = possessed ? NativeCreatureBreathExecution.ReadAuthoredTerms(catalog,
                effective.DefinitionId, id, effective.Resources) : null;
            bool open = gate.Length == 0 || gate[0].Rule.Available == true;
            var possession = possessed ? NativeCreatureCapabilityPossession.Possessed :
                NativeCreatureCapabilityPossession.Unresolved;
            var availability = !open ? NativeCreatureCapabilityAvailability.Unavailable :
                terms is not null ? NativeCreatureCapabilityAvailability.Available :
                    NativeCreatureCapabilityAvailability.Unresolved;
            if (availability == NativeCreatureCapabilityAvailability.Available)
                available.Add(new(id, terms!));
            states.Add(new(NativeCreatureCapabilityKind.ActivatedTrait, id, possession, availability,
                Array.AsReadOnly(gate.SelectMany(c => c.SourceOccurrenceIds).Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal).ToArray()),
                availability == NativeCreatureCapabilityAvailability.Available ? null :
                    "Activated trait gate closed or actual source/profile unresolved."));
        }
        // Direct area-damage support is not an exhaustive declaration of
        // all potential activated traits. Never infer absent from omission.
        return effective with { ActivatedTraits = available.AsReadOnly(), CapabilityStates = states.AsReadOnly() };
    }
}
