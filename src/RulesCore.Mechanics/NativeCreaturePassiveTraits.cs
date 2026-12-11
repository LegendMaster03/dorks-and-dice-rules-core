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
    internal static bool TryCompose(NativeCatalogSnapshot catalog,
        string definitionId, string occurrenceId, NativeCreatureInnateProfile innate,
        [NotNullWhen(true)] out NativeCreatureInnateProfile? composed,
        out IReadOnlyList<NativeCreaturePassiveMovementContribution>? movementContributions,
        out IReadOnlyList<NativeCreaturePassiveLightContribution>? lightContributions)
    {
        composed = null;
        movementContributions = null;
        lightContributions = null;
        if (innate.PassiveTraitGrants is not { Count: > 0 } grants)
        {
            composed = innate;
            return true;
        }
        if (grants.Count > 100) return false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var speeds = innate.MovementSpeeds is null ? new Dictionary<string, int>(StringComparer.Ordinal) :
            new Dictionary<string, int>(innate.MovementSpeeds, StringComparer.Ordinal);
        var movements = new List<NativeCreaturePassiveMovementContribution>();
        var lights = new List<NativeCreaturePassiveLightContribution>();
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
                movements.Add(new(grant.Id, grant.TraitId, definitionId, occurrenceId,
                    movement.Mode, movement.SpeedFeet, effect.Clone()));
            }
            else if (NativePassiveLightTrait.TryRead(catalog, effect, out var light))
            {
                // Never encode a range-free light rule as a numeric sense.
                if (innate.Senses?.ContainsKey(NativePassiveLightTrait.SenseId) == true)
                    return false;
                lights.Add(new(grant.Id, grant.TraitId, definitionId, occurrenceId,
                    NativePassiveLightTrait.RuleId, light.ActualLightLevel,
                    light.PerceivedLightLevel, effect.Clone()));
            }
            else return false;
        }
        composed = movements.Count == 0 ? innate : innate with { MovementSpeeds = speeds };
        movementContributions = movements.Count == 0 ? null : movements.AsReadOnly();
        lightContributions = lights.Count == 0 ? null : lights.AsReadOnly();
        return true;
    }
}
