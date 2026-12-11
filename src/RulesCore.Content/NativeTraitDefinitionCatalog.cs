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

    // Preserve the existing native family partition in one place during the
    // cutover. This is authored-family metadata, not inheritance permission.
    // An explicit domain declaration will replace this path convention.
    public static string? OriginFamily(NativeRuleEntity? entity) =>
        !IsOriginTrait(entity) ? null :
        entity.SourcePath.StartsWith("native/origination/biological/genes/", StringComparison.Ordinal)
            ? "biological" :
        entity.SourcePath.StartsWith("native/origination/construct-assembly/", StringComparison.Ordinal)
            ? "construct" : null;
}
