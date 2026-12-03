using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Internal adapter from verified earned features to the shared
/// equipment resolver. Never accepts raw client feature selections.</summary>
internal static class NativeEarnedClassEquipment
{
    internal static NativeEquipmentQualificationProjection Project(NativeCatalogSnapshot catalog,
        IReadOnlyList<NativeGrantedFeaturePresentation> features)
    {
        var sources = new List<NativeEquipmentQualificationSource>();
        foreach (var feature in features)
        {
            if (!catalog.TryGetById(feature.Id, out var entity) || entity is null)
                return Invalid();
            var definition = entity.Definition;
            if (!definition.TryGetProperty("equipmentProficiencyGrants", out _) &&
                !(definition.TryGetProperty("definition", out var nested) && nested.ValueKind == JsonValueKind.Object &&
                    nested.TryGetProperty("equipmentProficiencyGrants", out _)))
                continue;
            if (string.IsNullOrWhiteSpace(feature.ClassOccurrenceId) || feature.AcquisitionLevel is not (>= 1 and <= 20))
                return Invalid();
            sources.Add(new(feature.Id, feature.ClassOccurrenceId + ":" + feature.Id + ":" + feature.AcquisitionLevel));
        }
        return new NativeEquipmentQualifications(catalog).Resolve(new(catalog.RulesetId, catalog.Fingerprint, sources));

        NativeEquipmentQualificationProjection Invalid() => new(1, catalog.RulesetId, catalog.Fingerprint,
            "invalid", [], [], [new("earned-equipment-source-invalid", "grantedFeatures",
                "The verified feature lacks an authoritative equipment source identity.")]);
    }
}
