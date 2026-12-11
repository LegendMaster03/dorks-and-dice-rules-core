using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>One effective activated-trait profile with its existing
/// canonical source identity. Possession and availability remain separate
/// capability facts, and a closed gate does not delete the resource pool.</summary>
public sealed record NativeCreatureActivatedTrait(string TraitId, NativeCreatureBreathTerms Terms);

// Possessed sources survive a closed availability gate, but not loss of
// the actual acquisition. This is a read projection, not a receipt store.
public sealed record NativeCreatureActivatedTraitGrant(string TraitId, string GrantId,
    string RecipientOccurrenceId, NativeRecipientGrantIdentity? Acquisition = null);

internal static class NativeCreatureActivatedTraits
{
    internal static NativeEffectiveCreatureProjection? Compose(NativeCatalogSnapshot catalog,
        JsonElement definition, NativeEffectiveCreatureProjection effective,
        IReadOnlyList<NativeCreatureCapabilityContribution> contributions,
        IReadOnlyList<NativeApplicableRecipientGrant> acquired)
    {
        if (!NativeTraitGrantCatalog.TryReadGrants(definition, out var grants)) return null;
        var direct = grants.Where(g => catalog.TryGetById(g.TraitId, out var trait) &&
            trait.Definition.TryGetProperty("trait", out var payload) &&
            payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("areaDamage", out _))
            .GroupBy(g => g.TraitId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        var rules = contributions.Where(c => c.Rule.Kind == NativeCreatureCapabilityKind.ActivatedTrait)
            .GroupBy(c => c.Rule.TargetId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        var sources = new List<NativeCreatureActivatedTraitGrant>();
        var seen = new HashSet<NativeRecipientGrantIdentity>();
        foreach (var grant in acquired)
        {
            if (grant is null || grant.Recipient != "companion" ||
                grant.RecipientOccurrenceId != effective.OccurrenceId || grant.EffectKind != "trait" ||
                grant.Amount is not null || grant.ExecutorOccurrenceId is not null ||
                grant.ResourceProviderOccurrenceId is not null ||
                grant.Provenance is not { Count: > 0 and <= 100 } ||
                NativeCreatureBreathExecution.Decode(catalog, grant.EffectId) is null)
                return null;
            foreach (var source in grant.Provenance)
            {
                if (source is null || source.Recipient != "companion" || source.EffectKind != "trait" ||
                    source.EffectId != grant.EffectId || source.Repeatable || !seen.Add(source.Identity) ||
                    NativeRecipientFeatureGrants.Read(catalog, source.Identity.Acquisition) is not { } canonical ||
                    !canonical.Grants.Contains(source) || sources.Count >= 100)
                    return null;
                sources.Add(new(grant.EffectId, NativeAcquiredPassiveTraits.AcquisitionKey(source.Identity),
                    effective.OccurrenceId, source.Identity));
            }
        }
        if (direct.Count == 0 && rules.Count == 0 && sources.Count == 0) return effective;
        var available = new List<NativeCreatureActivatedTrait>();
        var states = (effective.CapabilityStates ?? []).ToList();
        foreach (var id in direct.Keys.Concat(rules.Keys).Concat(sources.Select(s => s.TraitId))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray())
        {
            var gate = rules.GetValueOrDefault(id) ?? [];
            if (gate.Select(c => c.Rule.Available).Distinct().Count() > 1) return null;
            var candidates = direct.GetValueOrDefault(id) ?? [];
            if (candidates.Length > 1) return null;
            // A conditional or unrecognized source is not automatically
            // acquired by opening a progression gate. Other grant routes
            // remain unresolved until their actual owners are integrated.
            if (candidates.Length == 1 && candidates[0].RequiredTrainingLevel == 0 &&
                candidates[0].RequiredFactIds is not { Count: > 0 })
                sources.Add(new(id, id, effective.OccurrenceId));
            bool possessed = sources.Any(s => s.TraitId == id);
            var terms = possessed ? NativeCreatureBreathExecution.ReadAuthoredTerms(catalog,
                id, effective.Resources) : null;
            bool open = gate.Length == 0 || gate[0].Rule.Available == true;
            var possession = possessed ? NativeCreatureCapabilityPossession.Possessed :
                NativeCreatureCapabilityPossession.Unresolved;
            var availability = !open ? NativeCreatureCapabilityAvailability.Unavailable :
                terms is not null ? NativeCreatureCapabilityAvailability.Available :
                    NativeCreatureCapabilityAvailability.Unresolved;
            if (availability == NativeCreatureCapabilityAvailability.Available)
                available.Add(new(id, terms!));
            states.Add(new(NativeCreatureCapabilityKind.ActivatedTrait, id, possession, availability,
                Array.AsReadOnly(gate.SelectMany(c => c.SourceOccurrenceIds)
                    .Concat(sources.Where(s => s.TraitId == id).Select(s => s.GrantId)).Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal).ToArray()),
                availability == NativeCreatureCapabilityAvailability.Available ? null :
                    "Activated trait gate closed or actual source/profile unresolved."));
        }
        // Direct area-damage support is not an exhaustive declaration of
        // all potential activated traits. Never infer absent from omission.
        return effective with { ActivatedTraits = available.AsReadOnly(), CapabilityStates = states.AsReadOnly(),
            ActivatedTraitGrants = sources.AsReadOnly() };
    }
}
