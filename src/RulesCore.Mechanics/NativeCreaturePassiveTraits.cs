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
        if (!NativeAcquiredPassiveTraits.TryRead(catalog, "companion", occurrenceId,
                acquired ?? [], out var resolved))
            return null;
        result.AddRange(resolved.Select(g => new Candidate(g.GrantId, g.TraitId,
            g.Acquisition.Acquisition.FeatureId, g.Acquisition)));
        return result;
    }

    internal static bool TryCompose(NativeCatalogSnapshot catalog,
        string definitionId, string occurrenceId, NativeCreatureInnateProfile innate,
        IReadOnlyList<NativeApplicableRecipientGrant>? acquired,
        [NotNullWhen(true)] out NativeCreatureInnateProfile? composed,
        out IReadOnlyList<NativeCreaturePassiveMovementContribution>? movementContributions,
        out IReadOnlyList<NativeCreaturePassiveLightContribution>? lightContributions,
        out IReadOnlyList<NativeCreaturePassiveDefenseContribution>? defenseContributions,
        out IReadOnlyList<NativeCreaturePassiveTypedDefenseContribution>? typedDefenseContributions)
    {
        composed = null;
        movementContributions = null;
        lightContributions = null;
        defenseContributions = null;
        typedDefenseContributions = null;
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
        var typedSources = new List<NativeCreaturePassiveTypedDefenseContribution>();
        var typedDefenses = (innate.DamageDefenses ?? []).ToList();
        if (innate.DamageDefenses is not null && !NativeCreatureDamageDefenses.Valid(innate.DamageDefenses))
            return false;
        foreach (var grant in grants)
        {
            if (grant is null || string.IsNullOrWhiteSpace(grant.Id) ||
                grant.Id.Length > 160 || grant.Id != grant.Id.Trim() ||
                grant.Id.Any(char.IsControl) || !seen.Add(grant.Id) ||
                string.IsNullOrWhiteSpace(grant.TraitId) ||
                !NativeAcquiredPassiveTraits.TryDecode(catalog, grant.TraitId, out var effect,
                    out var movement, out var light, out var resistance, out var darkvision, out var typedDefense) ||
                darkvision is not null || typedDefense?.RequiredCharacterLevel is not null)
                return false;
            if (movement is not null)
            {
                if (speeds.TryGetValue(movement.Mode, out var prior) && prior != movement.BaseSpeedFeet)
                    return false;
                speeds[movement.Mode] = movement.BaseSpeedFeet;
                movements.Add(new(grant.Id, grant.TraitId, grant.SourceDefinitionId, occurrenceId,
                    movement.Mode, movement.BaseSpeedFeet, effect.Clone(), grant.Acquisition));
            }
            else if (light is not null)
            {
                // Never encode a range-free light rule as a numeric sense.
                if (innate.Senses?.ContainsKey(NativePassiveLightTrait.SenseId) == true)
                    return false;
                lights.Add(new(grant.Id, grant.TraitId, grant.SourceDefinitionId, occurrenceId,
                    NativePassiveLightTrait.RuleId, light.ActualLightLevel,
                    light.PerceivedLightLevel, effect.Clone(), grant.Acquisition));
            }
            else if (resistance is not null)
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
                    id, resistance.DamageTypeId, resistance.Percent, resistance.SavingThrowAdvantageAgainst,
                    effect.Clone(), grant.Acquisition));
            }
            else if (typedDefense is not null)
            {
                var typed = typedDefense.Defense;
                var existing = typedDefenses.SingleOrDefault(d => d.Id == typed.Id);
                if (existing is not null && (existing != typed ||
                    !typedSources.Any(d => d.Defense.Id == typed.Id)))
                    return false;
                if (existing is null) typedDefenses.Add(typed);
                typedSources.Add(new(grant.Id, grant.TraitId, grant.SourceDefinitionId,
                    occurrenceId, typed, effect.Clone(), grant.Acquisition));
            }
            else return false;
        }
        if (!NativeCreatureDamageDefenses.Valid(typedDefenses)) return false;
        composed = movements.Count == 0 ? innate : innate with { MovementSpeeds = speeds };
        if (defenses.Count != 0 || typedSources.Count != 0)
            composed = composed with { DamageDefenses = typedDefenses.AsReadOnly() };
        movementContributions = movements.Count == 0 ? null : movements.AsReadOnly();
        lightContributions = lights.Count == 0 ? null : lights.AsReadOnly();
        defenseContributions = defenses.Count == 0 ? null : defenses.AsReadOnly();
        typedDefenseContributions = typedSources.Count == 0 ? null : typedSources.AsReadOnly();
        return true;
    }
}
