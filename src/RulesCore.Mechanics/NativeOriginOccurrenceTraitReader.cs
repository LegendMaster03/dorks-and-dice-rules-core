using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>
/// Select the existing Origin owner's contextual shape. This is only a read,
/// not a grant, acquisition proof, or reconciliation policy.
/// </summary>
internal static class NativeOriginOccurrenceTraitReader
{
    internal static bool TryRead(NativeCatalogSnapshot catalog, NativeRuleEntity? definition,
        NativeOriginCharacteristicIdentity identity, out JsonElement payload)
    {
        payload = default;
        if (definition is null || identity.Kind != NativeOriginCharacteristicKind.Trait ||
            identity.MechanicalDefinitionId != definition.Id)
            return false;
        var occurrence = identity.Occurrence;
        var path = occurrence.OccurrencePath;
        var source = occurrence.Source;
        if (source.Kind == NativeOriginSourceKind.Native &&
            catalog.TryGetById(source.Id, out var owner) &&
            owner.Category is ("construct-component" or "construct-design" or
                "construct-enhancement" or "construct-power-source" or "construct-material"))
        {
            if (path.StartsWith("/operationalOriginTraitIds/", StringComparison.Ordinal))
                return NativeTraitDefinitionCatalog.TryReadConstructPayload(catalog, definition, true, out payload);
            if (path.StartsWith("/installedOriginTraitIds/", StringComparison.Ordinal))
                return NativeTraitDefinitionCatalog.TryReadConstructPayload(catalog, definition, false, out payload);
            return false;
        }
        return NativeTraitDefinitionCatalog.TryReadBiologicalPayload(catalog, definition, out payload);
    }
}
