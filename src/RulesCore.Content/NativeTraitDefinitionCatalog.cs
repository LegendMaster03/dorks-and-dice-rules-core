using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace RulesCore.Content;

/// <summary>
/// One canonical trait category. Authored Origin family selects the existing
/// Origin payload contract; neither identity nor family grants an entitlement.
/// Origin traits remain excluded as direct-grant sources; an explicitly
/// supported source-neutral leaf can be a direct-grant target.
/// </summary>
public static class NativeTraitDefinitionCatalog
{
    public static bool IsTrait([NotNullWhen(true)] NativeRuleEntity? entity) =>
        entity?.Category == "trait";

    public static bool IsOriginTrait([NotNullWhen(true)] NativeRuleEntity? entity) =>
        IsTrait(entity) && OriginFamily(entity) is not null;

    public static bool SupportsDirectGrants([NotNullWhen(true)] NativeRuleEntity? entity) =>
        IsTrait(entity) && !entity.Definition.TryGetProperty("originFamily", out _);

    // Origin eligibility is independent of being a terminal target of an
    // explicitly authored direct grant. The first supported cross-domain
    // leaf is the range-free Low-Light Vision rule. This does not admit
    // parameterized genes, Construct organs, or Origin inheritance edges.
    public static bool SupportsDirectGrantTarget([NotNullWhen(true)] NativeRuleEntity? entity) =>
        SupportsDirectGrants(entity) ||
        (entity?.Id == "trait.low-light-vision" &&
         OriginFamily(entity) == "biological" &&
         TryReadOriginPayload(entity, out var payload) && IsLowLightPayload(payload));

    public static bool IsLowLightPayload(JsonElement payload) =>
        payload.ValueKind == JsonValueKind.Object &&
        payload.EnumerateObject().All(p => p.Name is "id" or "name" or "description" or "rule") &&
        payload.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() ==
            payload.EnumerateObject().Count() &&
        payload.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String &&
        id.GetString() == "low-light-vision" &&
        payload.TryGetProperty("rule", out var rule) && rule.ValueKind == JsonValueKind.String &&
        rule.GetString() == "rule.low-light-vision";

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
