using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>One authored inherent trait occurrence on a native creature
/// definition. This is not a player-submitted grant or a progression gate.</summary>
public sealed record NativeCreaturePassiveTraitGrant(string Id, string TraitId);

/// <summary>Bounded adapter into existing creature projection. Resolve each
/// authored occurrence once; unsupported effects never become partial grants.</summary>
internal static class NativeCreaturePassiveTraits
{
    private sealed record Candidate(string Id, string TraitId, string SourceDefinitionId,
        NativeRecipientGrantIdentity? Acquisition = null);

    internal static bool Supports(NativeCatalogSnapshot catalog, string traitId) =>
        catalog.TryGetById(traitId, out var definition) &&
        NativeTraitDefinitionCatalog.IsTrait(definition) &&
        definition.Definition.TryGetProperty("trait", out var effect) &&
        effect.ValueKind == JsonValueKind.Object &&
        effect.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() ==
            effect.EnumerateObject().Count() &&
        (NativePassiveMovementTrait.TryRead(effect, false, out var movement) &&
            movement.Mode == "climb" && NativePassiveMovementTrait.SupportsOrdinaryClimb(effect) ||
         NativePassiveLightTrait.TryRead(catalog, effect, out _) ||
         NativePassiveResistanceTrait.TryReadPoisonResilience(effect, out _, out _));

    // Only the verified existing recipient binder can supply acquired
    // contributions. Preserve each exact acquisition, not a chosen source.
    internal static string AcquisitionKey(NativeRecipientGrantIdentity identity) =>
        "acquired-trait:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(identity))));

    private static IReadOnlyList<Candidate>? Candidates(NativeCatalogSnapshot catalog,
        string definitionId, string occurrenceId, NativeCreatureInnateProfile innate,
        IReadOnlyList<NativeApplicableRecipientGrant>? acquired)
    {
        var result = new List<Candidate>();
        foreach (var grant in innate.PassiveTraitGrants ?? [])
        {
            if (grant is null) return null;
            result.Add(new(grant.Id, grant.TraitId, definitionId));
        }
        foreach (var grant in acquired ?? [])
        {
            if (grant is null || grant.Recipient != "companion" ||
                grant.RecipientOccurrenceId != occurrenceId || grant.EffectKind != "trait" ||
                grant.Amount is not null || grant.ExecutorOccurrenceId is not null ||
                grant.ResourceProviderOccurrenceId is not null ||
                grant.Provenance is not { Count: > 0 and <= 100 })
                return null;
            foreach (var source in grant.Provenance)
            {
                if (source is null || source.EffectKind != "trait" ||
                    source.Recipient != "companion" || source.EffectId != grant.EffectId ||
                    source.Repeatable ||
                    NativeRecipientFeatureGrants.Read(catalog, source.Identity.Acquisition) is not { } canonical ||
                    !canonical.Grants.Contains(source))
                    return null;
                result.Add(new(AcquisitionKey(source.Identity), source.EffectId,
                    source.Identity.Acquisition.FeatureId, source.Identity));
            }
        }
        return result;
    }
    internal static bool TryCompose(NativeCatalogSnapshot catalog,
        string definitionId, string occurrenceId, NativeCreatureInnateProfile innate,
        IReadOnlyList<NativeApplicableRecipientGrant>? acquired,
        [NotNullWhen(true)] out NativeCreatureInnateProfile? composed,
        out IReadOnlyList<NativeCreaturePassiveMovementContribution>? movementContributions,
        out IReadOnlyList<NativeCreaturePassiveLightContribution>? lightContributions,
        out IReadOnlyList<NativeCreaturePassiveDefenseContribution>? defenseContributions)
    {
        composed = null;
        movementContributions = null;
        lightContributions = null;
        defenseContributions = null;
        var grants = Candidates(catalog, definitionId, occurrenceId, innate, acquired);
        if (grants is null || grants.Count > 100) return false;
        if (grants.Count == 0)
        {
            composed = innate;
            return true;
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var speeds = innate.MovementSpeeds is null ? new Dictionary<string, int>(StringComparer.Ordinal) :
            new Dictionary<string, int>(innate.MovementSpeeds, StringComparer.Ordinal);
        var movements = new List<NativeCreaturePassiveMovementContribution>();
        var lights = new List<NativeCreaturePassiveLightContribution>();
        var defenses = new List<NativeCreaturePassiveDefenseContribution>();
        var typedDefenses = (innate.DamageDefenses ?? []).ToList();
        if (innate.DamageDefenses is not null && !NativeCreatureDamageDefenses.Valid(innate.DamageDefenses))
            return false;
        foreach (var grant in grants)
        {
            if (grant is null || string.IsNullOrWhiteSpace(grant.Id) ||
                grant.Id.Length > 160 || grant.Id != grant.Id.Trim() ||
                grant.Id.Any(char.IsControl) || !seen.Add(grant.Id) ||
                string.IsNullOrWhiteSpace(grant.TraitId) ||
                !catalog.TryGetById(grant.TraitId, out var definition) ||
                !NativeTraitDefinitionCatalog.IsTrait(definition) ||
                !definition.Definition.TryGetProperty("trait", out var effect) ||
                effect.ValueKind != JsonValueKind.Object ||
                effect.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() !=
                    effect.EnumerateObject().Count())
                return false;
            if (NativePassiveMovementTrait.TryRead(effect, false, out var movement) &&
                movement.Mode == "climb" && NativePassiveMovementTrait.SupportsOrdinaryClimb(effect))
            {
                if (speeds.TryGetValue(movement.Mode, out var prior) && prior != movement.SpeedFeet)
                    return false;
                speeds[movement.Mode] = movement.SpeedFeet;
                movements.Add(new(grant.Id, grant.TraitId, grant.SourceDefinitionId, occurrenceId,
                    movement.Mode, movement.SpeedFeet, effect.Clone(), grant.Acquisition));
            }
            else if (NativePassiveLightTrait.TryRead(catalog, effect, out var light))
            {
                // Never encode a range-free light rule as a numeric sense.
                if (innate.Senses?.ContainsKey(NativePassiveLightTrait.SenseId) == true)
                    return false;
                lights.Add(new(grant.Id, grant.TraitId, grant.SourceDefinitionId, occurrenceId,
                    NativePassiveLightTrait.RuleId, light.ActualLightLevel,
                    light.PerceivedLightLevel, effect.Clone(), grant.Acquisition));
            }
            else if (NativePassiveResistanceTrait.TryReadPoisonResilience(effect, out var resistance, out var against))
            {
                // A single nonrepeatable canonical effect receives one stable
                // typed defense identity. All independent occurrences survive.
                var id = grant.TraitId;
                var typed = new NativeCreatureDamageDefense(id, resistance.DamageTypeId,
                    "resistance", resistance.Percent);
                var existing = typedDefenses.SingleOrDefault(d => d.Id == id);
                if (existing is not null && (existing != typed ||
                    !defenses.Any(d => d.DamageDefenseId == id)))
                    return false;
                if (existing is null) typedDefenses.Add(typed);
                defenses.Add(new(grant.Id, grant.TraitId, grant.SourceDefinitionId, occurrenceId,
                    id, resistance.DamageTypeId, resistance.Percent, against, effect.Clone(), grant.Acquisition));
            }
            else return false;
        }
        composed = movements.Count == 0 ? innate : innate with { MovementSpeeds = speeds };
        if (defenses.Count != 0) composed = composed with { DamageDefenses = typedDefenses.AsReadOnly() };
        movementContributions = movements.Count == 0 ? null : movements.AsReadOnly();
        lightContributions = lights.Count == 0 ? null : lights.AsReadOnly();
        defenseContributions = defenses.Count == 0 ? null : defenses.AsReadOnly();
        return true;
    }
}
