using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace RulesCore.Content;

/// <summary>
/// Shared definition identity and current authoring-domain boundary. Neither a
/// catalog match nor a domain classification establishes an acquired grant.
/// This first reconciliation step preserves the existing two authoring kinds;
/// their encoding will be replaced together with the remaining category consumers.
/// </summary>
public static class NativeTraitDefinitionCatalog
{
    public static bool IsTrait([NotNullWhen(true)] NativeRuleEntity? entity) =>
        entity?.Category is "trait" or "origin-trait";

    public static bool IsOriginTrait([NotNullWhen(true)] NativeRuleEntity? entity) =>
        entity?.Category == "origin-trait";

    // The existing direct-grant graph is distinct from Origin manifestation.
    // A recognized Origin definition does not implicitly enter that graph.
    public static bool SupportsDirectGrants([NotNullWhen(true)] NativeRuleEntity? entity) =>
        entity?.Category == "trait";

    public static bool TryReadOriginPayload([NotNullWhen(true)] NativeRuleEntity? entity,
        out JsonElement payload)
    {
        payload = default;
        return IsOriginTrait(entity) &&
            entity.Definition.TryGetProperty("trait", out payload) &&
            payload.ValueKind == JsonValueKind.Object;
    }

    // Family is an authored Origin domain, not an acquisition or transmission
    // entitlement. Directory placement is provenance only.
    public static string? OriginFamily(NativeRuleEntity? entity) =>
        IsOriginTrait(entity) &&
        entity.Definition.TryGetProperty("originFamily", out var family) &&
        family.ValueKind == JsonValueKind.String &&
        family.GetString() is "biological" or "construct"
            ? family.GetString() : null;

    internal static void ValidateOriginFamilies(IEnumerable<NativeRuleEntity> entities)
    {
        foreach (var entity in entities)
        {
            // Unclassified older isolated fixtures remain usable as Origin
            // payloads, but do not acquire a family from their file path.
            if (!entity.Definition.TryGetProperty("originFamily", out _))
                continue;
            if (entity.Definition.EnumerateObject().Count(p => p.Name == "originFamily") != 1 ||
                OriginFamily(entity) is null ||
                !TryReadOriginPayload(entity, out _))
                throw new NativeCatalogLoadException("invalid_trait_origin_family",
                    entity.Id + ": Origin family requires an applicable canonical Origin trait payload.");
        }
    }
}
