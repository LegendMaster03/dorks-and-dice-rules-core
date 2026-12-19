using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeGeneralFeatOpportunity(string Id, int CharacterLevel);

/// <summary>Read-only shared advancement schedule. Earning or displaying a
/// milestone does not authorize committing a feat or spending it twice.</summary>
public static class NativeGeneralFeatProgression
{
    public const string RuleId = "rule.general-feat-progression";

    // Source eligibility only. A combat label never grants a bonus choice or
    // changes how many general choices the character has earned.
    public static bool IsCombatFeat(NativeCatalogSnapshot catalog, string featId) =>
        catalog.TryGetById(featId, out var feat) && feat?.Category == "feat" &&
        NativeRecipientFeatureGrants.True(feat.Definition, "combatFeat");


    public static IReadOnlyList<NativeGeneralFeatOpportunity>? Earned(
        NativeCatalogSnapshot catalog, int totalCharacterLevel)
    {
        if (totalCharacterLevel < 0 || !catalog.TryGetById(RuleId, out var entity) || entity is null ||
            !entity.Definition.TryGetProperty("definition", out var body) ||
            body.ValueKind != JsonValueKind.Object ||
            Number(body, "maximumCharacterLevel") is not (>= 1 and <= 20) ||
            !body.TryGetProperty("segments", out var segments) ||
            segments.ValueKind != JsonValueKind.Array || segments.GetArrayLength() is < 1 or > 20)
            return null;
        var maximum = Number(body, "maximumCharacterLevel")!.Value;
        var level = 0;
        var opportunities = new List<NativeGeneralFeatOpportunity>();
        foreach (var segment in segments.EnumerateArray())
        {
            if (Number(segment, "interval") is not (>= 1 and <= 20) ||
                Number(segment, "opportunities") is not (>= 1 and <= 20))
                return null;
            var interval = Number(segment, "interval")!.Value;
            var count = Number(segment, "opportunities")!.Value;
            for (var i = 0; i < count; i++)
            {
                level += interval;
                if (level > maximum) return null;
                if (level <= totalCharacterLevel)
                    opportunities.Add(new(FormattableString.Invariant($"general-feat:character-level:{level}"), level));
            }
        }
        return opportunities.AsReadOnly();
    }

    private static int? Number(JsonElement json, string field) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(field, out var value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;
}
