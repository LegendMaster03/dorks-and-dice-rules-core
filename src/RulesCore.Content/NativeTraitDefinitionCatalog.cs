using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace RulesCore.Content;

/// <summary>
/// One canonical trait category. Authored Origin family selects the existing
/// Origin payload contract; neither identity nor family grants an entitlement.
/// The direct-grant graph remains bounded to its existing non-Origin domain
/// until a receiving owner explicitly supports additional trait payloads.
/// </summary>
public static class NativeTraitDefinitionCatalog
{
    public static bool IsTrait([NotNullWhen(true)] NativeRuleEntity? entity) =>
        entity?.Category == "trait";

    public static bool IsOriginTrait([NotNullWhen(true)] NativeRuleEntity? entity) =>
        IsTrait(entity) && OriginFamily(entity) is not null;

    public static bool SupportsDirectGrants([NotNullWhen(true)] NativeRuleEntity? entity) =>
        IsTrait(entity) && !entity.Definition.TryGetProperty("originFamily", out _);

    public static bool TryReadOriginPayload([NotNullWhen(true)] NativeRuleEntity? entity,
        out JsonElement payload)
    {
        payload = default;
        return IsOriginTrait(entity) &&
            entity.Definition.TryGetProperty("trait", out payload) &&
            payload.ValueKind == JsonValueKind.Object;
    }

    // Family is an authored Origin domain, not acquisition or transmission
    // permission. Directory placement is provenance only.
    public static string? OriginFamily(NativeRuleEntity? entity) =>
        IsTrait(entity) &&
        entity.Definition.TryGetProperty("originFamily", out var family) &&
        family.ValueKind == JsonValueKind.String &&
        family.GetString() is "biological" or "construct"
            ? family.GetString() : null;

    internal static void ValidateOriginFamilies(IEnumerable<NativeRuleEntity> entities)
    {
        foreach (var entity in entities)
        {
            if (entity.Category == "origin-trait")
                throw new NativeCatalogLoadException("invalid_trait_origin_family",
                    entity.Id + ": Use kind trait with an explicit Origin family.");
            if (!entity.Definition.TryGetProperty("originFamily", out _))
                continue;
            if (entity.Definition.EnumerateObject().Count(p => p.Name == "originFamily") != 1 ||
                !TryReadOriginPayload(entity, out _))
                throw new NativeCatalogLoadException("invalid_trait_origin_family",
                    entity.Id + ": Origin family requires an applicable canonical trait payload.");
        }
    }
}
