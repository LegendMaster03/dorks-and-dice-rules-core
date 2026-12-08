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
        NativeCharacterRequest primary, NativeEquipmentQualificationProjection? features, bool advancementValid, bool requireComplete = false)
    {
        var sources = new List<NativeEquipmentQualificationSource>();
        if (advancementValid)
            for (var i = 0; i < primary.Advancements.Count; i++)
            {
                var track = primary.Advancements[i];
                if (!catalog.TryGetById(track.ClassId, out var entity) || entity is null ||
                    !entity.Definition.TryGetProperty("definition", out var definition) ||
                    definition.ValueKind != JsonValueKind.Object ||
                    (!entity.Definition.TryGetProperty("equipmentTrainingGrants", out _) &&
                     !definition.TryGetProperty("equipmentTrainingGrants", out _))) continue;
                sources.Add(new(track.ClassId, track.OccurrenceId, i == 0 ? "standard" : "multiclass", track.Level));
            }
        var entries = new NativeEquipmentQualifications(catalog).ResolveEstablished(
            new(catalog.RulesetId, catalog.Fingerprint, sources,
                NativeEarnedClassEquipment.SelectSourceChoices(sources, primary.ClassEquipmentSelections)));
        var life = primary.SavedLifeExperiences is null ? null :
            NativeSavedLifeExperienceSources.Resolve(catalog, primary.SavedLifeExperiences);
        NativeCharacterEquipmentComposition Compose(IReadOnlyList<NativeLifeExperienceEquipmentReplacement> alternatives) =>
            NativeCharacterEquipmentComposer.ComposeKnown(catalog, life?.ResolvedEquipment,
                entries, alternatives, life?.ResolvedEquipment is not null
                    ? life.EquipmentReplacements : null, features, requireComplete);
        var baseline = Compose([]);
        var composed = baseline;
        var selections = primary.EquipmentDuplicateSelections;
        if (primary.EquipmentAlternatives is { Count: > 0 })
        {
            // The older exact-provenance input remains available, but a
            // caller may not submit the same decisions through two paths.
            if (selections is { Count: > 0 }) composed = InvalidSelections();
            else
            {
                var candidate = Compose(primary.EquipmentAlternatives);
                composed = candidate.Status == "invalid" ? InvalidSelections() : candidate;
            }
        }
        else if (selections is { Count: > 0 })
        {
            var choices = baseline.RequiredChoices.ToDictionary(c => c.ChoiceKey, StringComparer.Ordinal);
            if (selections.Count > 100 || selections.Any(p =>
                !choices.TryGetValue(p.Key, out var choice) ||
                !choice.EligibleQualificationIds.Contains(p.Value, StringComparer.Ordinal)))
                composed = InvalidSelections();
            else
            {
                var candidate = Compose(selections.Select(p => new NativeLifeExperienceEquipmentReplacement(
                    choices[p.Key].Provenance, choices[p.Key].OriginalQualificationId, p.Value)).ToArray());
                composed = candidate.Status == "invalid" ? InvalidSelections() : candidate;
            }
        }
        composed = composed with { DuplicateChoiceOptions = baseline.RequiredChoices };

        NativeCharacterEquipmentComposition InvalidSelections() => baseline with
        {
            Issues = baseline.Issues.Append(new NativeIssue("equipment-duplicate-selections-invalid",
                "equipmentDuplicateSelections", "Review saved replacement choices against the current authored sources.")).ToArray()
        };
        if (primary.SavedLifeExperiences is not null && life?.ResolvedEquipment is null)
            composed = composed with { Issues = composed.Issues.Append(new NativeIssue(
                "life-equipment-source-unresolved", "savedLifeExperiences",
                "Saved Life Experience qualifications could not be completely resolved.")).ToArray() };
        var knownKeys = (composed.SourceChoices ?? []).Select(c => c.ChoiceKey).ToHashSet(StringComparer.Ordinal);
        if (primary.ClassEquipmentSelections?.Keys.Any(key => !knownKeys.Contains(key)) == true)
            composed = composed with { Issues = composed.Issues.Append(new NativeIssue(
                "equipment-source-selection-obsolete", "classEquipmentSelections",
                "Saved equipment selections reference a source or choice that is no longer earned.")).ToArray() };
        return composed;
    }
}
