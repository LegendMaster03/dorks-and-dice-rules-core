using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Internal adapter from verified earned features to the shared
/// equipment resolver. Never accepts raw client feature selections.</summary>
internal static class NativeEarnedClassEquipment
{
    internal static NativeEquipmentQualificationProjection Project(NativeCatalogSnapshot catalog,
        IReadOnlyList<NativeGrantedFeaturePresentation> features,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? selections = null)
    {
        var sources = new List<NativeEquipmentQualificationSource>();
        foreach (var feature in features)
        {
            if (!catalog.TryGetById(feature.Id, out var entity) || entity is null)
                return Invalid();
            var definition = entity.Definition;
            if (!definition.TryGetProperty("equipmentTrainingGrants", out _) &&
                !(definition.TryGetProperty("definition", out var nested) && nested.ValueKind == JsonValueKind.Object &&
                    nested.TryGetProperty("equipmentTrainingGrants", out _)))
                continue;
            if (string.IsNullOrWhiteSpace(feature.ClassOccurrenceId) || feature.AcquisitionLevel is not (>= 1 and <= 20))
                return Invalid();
            sources.Add(new(feature.Id, feature.ClassOccurrenceId + ":" + feature.Id + ":" + feature.AcquisitionLevel,
                ClassLevel: feature.AcquisitionLevel));
        }
        return new NativeEquipmentQualifications(catalog).ResolveEstablished(new(catalog.RulesetId, catalog.Fingerprint,
            sources, SelectSourceChoices(sources, selections)));

        NativeEquipmentQualificationProjection Invalid() => new(1, catalog.RulesetId, catalog.Fingerprint,
            "invalid", [], [], [new("earned-equipment-source-invalid", "grantedFeatures",
                "The verified feature lacks an authoritative equipment source identity.")]);
    }

    // Each independently derived source set receives only choices scoped to
    // its own occurrences. The final composition reports obsolete keys.
    internal static IReadOnlyDictionary<string, IReadOnlyList<string>>? SelectSourceChoices(
        IReadOnlyList<NativeEquipmentQualificationSource> sources,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? selections)
    {
        if (selections is null) return null;
        var occurrences = sources.Select(s => s.OccurrenceId).ToHashSet(StringComparer.Ordinal);
        return selections.Where(p =>
        {
            var separator = p.Key.IndexOf('/');
            return separator > 0 && occurrences.Contains(p.Key[..separator]);
        }).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
    }
}
