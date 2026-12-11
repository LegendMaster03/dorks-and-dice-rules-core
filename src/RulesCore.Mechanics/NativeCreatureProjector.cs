using System.Collections.Frozen;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>
/// Non-executable preliminary creature facts. Source-shaped abilities and text
/// are never represented as successfully translated native combat effects.
/// </summary>
public sealed record NativeCreatureProjection(
    string RulesetId,
    string Fingerprint,
    string EntityId,
    string Status,
    IReadOnlyDictionary<string, NativeNumeric> Values,
    IReadOnlyList<NativeIssue> Issues,
    string? ChallengeRating = null);

public sealed class NativeCreatureProjector(NativeCatalogSnapshot catalog)
{
    public NativeEffectiveCreatureProjection ProjectEffective(NativeEffectiveCreatureRequest request) =>
        NativeEffectiveCreature.Resolve(catalog, request);

    /// <summary>Read-only inherent light perception for the pinned native
    /// creature projection. This is not a visibility, detection or traversal
    /// decision. Missing trait coverage does not prove ordinary vision.</summary>
    public NativeLightPerception ProjectInherentLightPerception(
        NativeEffectiveCreatureRequest request, string actualLightLevel)
    {
        var creature = ProjectEffective(request);
        if (creature.Status != "partial" ||
            creature.PassiveLightTraits is not { Count: > 0 } traits ||
            creature.CapabilityFacts?.States.SingleOrDefault(s =>
                s.Kind == NativeCreatureCapabilityKind.Sense &&
                s.TargetId == NativePassiveLightTrait.SenseId)?.Availability !=
                NativeCreatureCapabilityAvailability.Available)
            return new("unresolved", null);
        // Identical effects are composed once; every source remains visible
        // on the effective projection. Do not infer other senses.
        return NativePassiveLightTrait.Perceive(actualLightLevel,
            traits[0].ActualLightLevel, traits[0].PerceivedLightLevel);
    }

    /// <summary>Read an established foundation from the trusted individual owner.
    /// Not a public client projection input or permission to create an individual.</summary>
    public NativeCreatureFoundationReadResult ProjectOwnerLoadedFoundation(
        NativeCreatureFoundationScope scope, INativeCreatureFoundationReadAuthority authority) =>
        NativeCreatureFoundation.Project(catalog, scope, authority);

    /// <summary>Resolve authored progression from actual earned source evidence.
    /// The existing owner verifies application and current state; this is a read only.</summary>
    public NativeCreatureAdvancementReadResult ProjectOwnerLoadedAdvancement(
        NativeCreatureFoundationScope scope, INativeCreatureAdvancementReadAuthority authority) =>
        NativeCreatureAdvancement.Project(catalog, scope, authority);

    public NativeCreatureProjection Project(string entityId)
    {
        var values = new SortedDictionary<string, NativeNumeric>(StringComparer.Ordinal);
        var issues = new List<NativeIssue>();
        string? challengeRating = null;
        if (!catalog.TryGetById(entityId, out var record) || record?.Category != "monster")
        {
            issues.Add(new("native-monster-unavailable", entityId, "Monster identity unavailable."));
            return Result("unavailable");
        }
        if (!TryObject(record.Definition, "definition", out var definition))
        {
            issues.Add(new("stat-block-unconverted", entityId, "Native typed stats unavailable."));
            return Result("unsupported");
        }
        var abilities = NativeCreatureStatblockReader.SourceAbilityScores(definition);
        foreach (var ability in NativeCreatureStatblockReader.AbilityNames)
        {
            if (abilities.TryGetValue(ability, out var score))
            {
                values[$"ability.{ability}.score"] = new("resolved", score);
                values[$"ability.{ability}.modifier"] = new("resolved",
                    NativeStatisticArithmetic.AbilityModifier(score));
            }
            else issues.Add(new("ability-unconverted", $"{entityId}.{ability}",
                "Source ability is absent or not normalized."));
        }
        if (NativeCreatureStatblockReader.NormalArmor(definition) is int normal)
            values["ac.normal"] = new("resolved", normal);
        else issues.Add(new("defense-unconverted", entityId,
            "Normal AC is not a single numeric value."));
        // Normal AC alone cannot be decomposed into Touch and Flat-Footed contributions.
        values["ac.touch"] = new("unsupported", null, "Typed defenses are required.");
        values["ac.flat-footed"] = new("unsupported", null, "Typed defenses are required.");
        if (TryObject(definition, "hp", out var hitPoints) &&
            ReadNumber(hitPoints, "average") is int hp)
            values["hit-points.maximum"] = new("resolved", hp);
        else issues.Add(new("hit-points-unconverted", entityId, "Source HP is not normalized."));
        if (TryObject(definition, "speed", out var speeds))
            foreach (var move in speeds.EnumerateObject())
                if (move.Value.ValueKind == JsonValueKind.Number && move.Value.TryGetInt32(out var feet))
                    values[$"movement.{move.Name}"] = new("resolved", feet);
        // CR is preserved as a source-defined string (including fractional CR); it
        // is informational and must not be mistaken for a native proficiency rule.
        challengeRating = NativeCreatureStatblockReader.SourceChallengeText(definition);

        // The 2024 source initiative proficiency multiplier is *not* an
        // initiative modifier. Falling back to Dexterity would silently discard
        // the explicit initiative bonus and produce incorrect encounter order.
        if (definition.TryGetProperty("initiative", out var initiative))
        {
            if (initiative.ValueKind == JsonValueKind.Number && initiative.TryGetInt32(out var direct))
                values["initiative"] = new("resolved", direct);
            else if (initiative.ValueKind == JsonValueKind.Object &&
                     ReadNumber(initiative, "bonus") is int explicitBonus)
                values["initiative"] = new("resolved", explicitBonus);
            else
            {
                values["initiative"] = new("unsupported", null,
                    "Declared source initiative profile has no approved native computation.");
                issues.Add(new("initiative-profile-unconverted", entityId,
                    "Explicit source initiative proficiency must not be ignored."));
            }
        }
        else if (values.TryGetValue("ability.dexterity.modifier", out var dex) &&
                 dex.Value is int dexModifier)
            values["initiative"] = new("resolved", dexModifier);
        // Attacks, traits, defenses, spell effects and source authorization remain explicit.
        issues.Add(new("source-conversion-required", entityId,
            "Imported/source-shaped monster content has not passed versioned mechanics conversion."));
        return Result("partial");

        NativeCreatureProjection Result(string status) =>
            new(catalog.RulesetId, catalog.Fingerprint, entityId, status,
                values.ToFrozenDictionary(StringComparer.Ordinal), issues.ToArray(),
                challengeRating);
    }

    private static bool TryObject(JsonElement parent, string name, out JsonElement result)
    {
        result = default;
        return parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out result) &&
            result.ValueKind == JsonValueKind.Object;
    }
    private static int? ReadNumber(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;
}
