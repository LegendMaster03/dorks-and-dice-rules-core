using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Owner-supplied saved source identities and selections, not
/// qualification assertions. Only a read-only native calculation is authorized
/// by ordinary character projection; complete authority remains independent.</summary>
public sealed record NativeSavedLifeExperienceInput(NativeLifeExperienceProposal Proposal,
    Guid? UpbringingSelectionId, Guid? BackgroundSelectionId);

internal static class NativeCharacterEquipmentProjection
{
    internal static NativeCharacterEquipmentComposition ProjectKnown(NativeCatalogSnapshot catalog,
        NativeCharacterRequest primary, NativeEquipmentQualificationProjection? features, bool advancementValid)
    {
        var sources = new List<NativeEquipmentQualificationSource>();
        if (advancementValid)
            for (var i = 0; i < primary.Advancements.Count; i++)
            {
                var track = primary.Advancements[i];
                if (!catalog.TryGetById(track.ClassId, out var entity) || entity is null ||
                    !entity.Definition.TryGetProperty("definition", out var definition) ||
                    definition.ValueKind != JsonValueKind.Object ||
                    (!entity.Definition.TryGetProperty("equipmentProficiencyGrants", out _) &&
                     !definition.TryGetProperty("equipmentProficiencyGrants", out _))) continue;
                sources.Add(new(track.ClassId, track.OccurrenceId, i == 0 ? "standard" : "multiclass"));
            }
        var entries = new NativeEquipmentQualifications(catalog).ResolveEstablished(
            new(catalog.RulesetId, catalog.Fingerprint, sources, primary.ClassEquipmentSelections));
        var life = primary.SavedLifeExperiences is null ? null :
            NativeSavedLifeExperienceSources.Resolve(catalog, primary.SavedLifeExperiences);
        var composed = NativeCharacterEquipmentComposer.ComposeKnown(catalog, life?.ResolvedEquipment,
            entries, primary.EquipmentAlternatives ?? [], life?.ResolvedEquipment is not null
                ? life.EquipmentReplacements : null, features);
        if (primary.SavedLifeExperiences is not null && life?.ResolvedEquipment is null)
            composed = composed with { Issues = composed.Issues.Append(new NativeIssue(
                "life-equipment-source-unresolved", "savedLifeExperiences",
                "Saved Life Experience qualifications could not be completely resolved.")).ToArray() };
        return composed;
    }
}
