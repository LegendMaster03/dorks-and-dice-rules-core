using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeCharacterEquipmentDuplicateChoice(
    NativeEquipmentQualificationProvenance Provenance, string OriginalQualificationId,
    IReadOnlyList<string> EligibleQualificationIds)
{
    // Stable saved selection key; clients never reconstruct provenance or
    // manufacture a grant occurrence from a selected target ID.
    public string ChoiceKey => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes(string.Join("\\n", Provenance.SourceId,
            Provenance.SourceOccurrenceId, Provenance.GrantId, OriginalQualificationId))));
}

public sealed record NativeEquipmentTrainingSummary(string Id, string Name, string Category,
    int? TrainingLevel = null, int? MasteryLevel = null, bool EstablishedOnly = false);

public sealed record NativeCharacterEquipmentComposition(
    string Status, NativeEquipmentQualificationProjection? Equipment,
    IReadOnlyList<NativeLifeExperienceEquipmentReplacement> Replacements,
    IReadOnlyList<NativeCharacterEquipmentDuplicateChoice> RequiredChoices,
    IReadOnlyList<NativeIssue> Issues,
    // A read-only projection can include established coverage without
    // claiming that all earned sources or duplicate choices are resolved.
    NativeEquipmentQualificationProjection? EstablishedEquipment = null,
    IReadOnlyList<NativeEquipmentQualificationChoice>? SourceChoices = null,
    string? CoverageScope = null,
    IReadOnlyList<NativeCharacterEquipmentDuplicateChoice>? DuplicateChoiceOptions = null,
    IReadOnlyList<NativeEquipmentTrainingSummary>? TrainingSummary = null);

/// <summary>
/// Combine native-qualified occurrences, not item ownership or proficiency
/// assertions. Only exact duplicate specific-tool grants offer a replacement;
/// overlapping groups and numerical advancements are not replacement choices.
/// </summary>
public static class NativeCharacterEquipmentComposer
{
    public static NativeCharacterEquipmentComposition Compose(
        NativeCatalogSnapshot catalog, NativeEquipmentQualificationProjection life,
        NativeEquipmentQualificationRequest otherSources,
        IReadOnlyList<NativeLifeExperienceEquipmentReplacement> alternatives,
        IReadOnlyList<NativeLifeExperienceEquipmentReplacement>? lifeReplacements = null,
        NativeEquipmentQualificationProjection? verifiedClassEquipment = null)
    {
        NativeCharacterEquipmentComposition Reject(string code, string detail) =>
            new("invalid", null, [], [], [new(code, "equipment", detail)]);
        if (life?.Status != "resolved" || life.RulesetId != catalog.RulesetId ||
            life.Fingerprint != catalog.Fingerprint || otherSources is null ||
            alternatives is null || alternatives.Count > 100)
            return Reject("character-equipment-input-invalid", "Complete native source projections and bounded choices are required.");

        var other = new NativeEquipmentQualifications(catalog).Resolve(otherSources);
        if (other.Status != "resolved")
            return new(other.Status, other, [], [], other.Issues);
        return ComposeResolved(catalog, life, other, otherSources.Sources.Select(s => s.OccurrenceId).ToArray(),
            alternatives, lifeReplacements, verifiedClassEquipment);
    }

    /// <summary>Apply owner-restored choices against the complete verified source
    /// set. The issued key, not caller-constructed provenance, identifies the
    /// duplicate. The ordinary preview uses the same choice resolver.</summary>
    public static NativeCharacterEquipmentComposition ComposeSelected(
        NativeCatalogSnapshot catalog, NativeEquipmentQualificationProjection life,
        NativeEquipmentQualificationRequest otherSources,
        IReadOnlyDictionary<string, string>? selections,
        IReadOnlyList<NativeLifeExperienceEquipmentReplacement>? lifeReplacements = null,
        NativeEquipmentQualificationProjection? verifiedClassEquipment = null)
    {
        var selected = Select(alternatives => Compose(catalog, life, otherSources, alternatives,
            lifeReplacements, verifiedClassEquipment), selections, out var invalid);
        return invalid ? selected with { Status = "invalid", Equipment = null } : selected;
    }

    internal static NativeCharacterEquipmentComposition Select(
        Func<IReadOnlyList<NativeLifeExperienceEquipmentReplacement>, NativeCharacterEquipmentComposition> compose,
        IReadOnlyDictionary<string, string>? selections, out bool invalid)
    {
        var baseline = compose([]);
        var selected = baseline;
        invalid = false;
        if (selections is { Count: > 0 } && baseline.Status != "invalid")
        {
            var choices = baseline.RequiredChoices.ToDictionary(c => c.ChoiceKey, StringComparer.Ordinal);
            if (selections.Count > 100 || selections.Any(p =>
                !choices.TryGetValue(p.Key, out var choice) ||
                !choice.EligibleQualificationIds.Contains(p.Value, StringComparer.Ordinal)))
                invalid = true;
            else
            {
                var candidate = compose(selections.Select(p => new NativeLifeExperienceEquipmentReplacement(
                    choices[p.Key].Provenance, choices[p.Key].OriginalQualificationId, p.Value)).ToArray());
                invalid = candidate.Status == "invalid";
                if (!invalid) selected = candidate;
            }
            if (invalid)
                selected = baseline with
                {
                    Issues = baseline.Issues.Append(new NativeIssue("equipment-duplicate-selections-invalid",
                        "equipmentDuplicateSelections", "Review saved replacement choices against the current authored sources.")).ToArray()
                };
        }
        return selected with { DuplicateChoiceOptions = baseline.RequiredChoices };
    }

    // The ordinary character path independently derives the known source
    // subset. It can not certify that omitted Origin/acquired sources are absent.
    internal static NativeCharacterEquipmentComposition ComposeKnown(NativeCatalogSnapshot catalog,
        NativeEquipmentQualificationProjection? life,
        NativeEquipmentQualificationProjection? classEntries,
        IReadOnlyList<NativeLifeExperienceEquipmentReplacement> alternatives,
        IReadOnlyList<NativeLifeExperienceEquipmentReplacement>? lifeReplacements,
        NativeEquipmentQualificationProjection? classFeatures, bool requireComplete = false)
    {
        var empty = new NativeEquipmentQualificationProjection(1, catalog.RulesetId, catalog.Fingerprint,
            "resolved", [], [], []);
        bool Current(NativeEquipmentQualificationProjection? p) => p is not null &&
            p.RulesetId == catalog.RulesetId && p.Fingerprint == catalog.Fingerprint &&
            p.Status is "resolved" or "partial";
        var local = Current(life) ? life! : empty;
        var entries = Current(classEntries) ? classEntries! : empty;
        var features = Current(classFeatures) ? classFeatures! : empty;
        // Reuse the exact same duplicate/occurrence reducer over the validated
        // known subset. Its result remains partial at the public boundary.
        var composed = ComposeResolved(catalog, local with { Status = "resolved" },
            entries with { Status = "resolved" },
            entries.Qualifications.SelectMany(q => q.Provenance).Select(p => p.SourceOccurrenceId).Distinct().ToArray(),
            alternatives, Current(life) ? lifeReplacements : null, features with { Status = "resolved" });
        var established = composed.Equipment ?? composed.EstablishedEquipment;
        var sourceChoices = (classEntries?.RequiredChoices ?? [])
            .Concat(classFeatures?.RequiredChoices ?? []).ToArray();
        var issues = (life?.Issues ?? []).Concat(classEntries?.Issues ?? []).Concat(classFeatures?.Issues ?? [])
            .Concat(composed.Issues).ToArray();
        // Only a trusted caller that has closed every source category may
        // request complete composition. Each independent resolver must also
        // have succeeded; do not convert a fallback empty subset into zero.
        if (requireComplete && life is { Status: "resolved" } && Current(life) &&
            classEntries is { Status: "resolved" } && Current(classEntries) &&
            classFeatures is { Status: "resolved" } && Current(classFeatures) &&
            composed is { Status: "resolved", Equipment: not null } && issues.Length == 0 &&
            sourceChoices.All(choice => choice.Status == "resolved"))
            return composed with { CoverageScope = "composed", SourceChoices = sourceChoices,
                TrainingSummary = DescribeTraining(catalog, composed.Equipment, false) };
        return composed with
        {
            Status = composed.Status == "invalid" ? "invalid" : "partial",
            Equipment = null,
            EstablishedEquipment = established is null ? null : established with { Status = "partial" },
            SourceChoices = sourceChoices,
            CoverageScope = "known-sources",
            TrainingSummary = composed.Status == "invalid" ? null : DescribeTraining(catalog, established, true),
            Issues = issues
        };
    }

    private static IReadOnlyList<NativeEquipmentTrainingSummary>? DescribeTraining(NativeCatalogSnapshot catalog,
        NativeEquipmentQualificationProjection? projection, bool partial)
    {
        if (projection is null) return null;
        var resolver = new NativeEquipmentQualifications(catalog);
        var result = new List<NativeEquipmentTrainingSummary>();
        foreach (var qualification in projection.Qualifications)
        {
            if (!catalog.TryGetById(qualification.QualificationId, out var definition) ||
                definition?.Category is not ("equipment-type" or "equipment-group"))
                continue;
            // Duplicate tool choices may replace the target; the known subset
            // does not certify those choices. Keep tools in Competencies.
            if (qualification.EquipmentCategory == "tool") continue;
            var coverage = definition.Category == "equipment-type" ? resolver.Covers(
                projection with { Status = "resolved" }, definition.Id) : null;
            if (coverage is { Status: not "resolved" } || coverage is { TrainingLevel: < 1 }) continue;
            result.Add(new(definition.Id, definition.Name, qualification.EquipmentCategory,
                coverage?.TrainingLevel, partial ? null : coverage?.MasteryLevel, partial));
        }
        return result;
    }

    private static NativeCharacterEquipmentComposition ComposeResolved(NativeCatalogSnapshot catalog,
        NativeEquipmentQualificationProjection life, NativeEquipmentQualificationProjection other,
        IReadOnlyList<string> otherOccurrences, IReadOnlyList<NativeLifeExperienceEquipmentReplacement> alternatives,
        IReadOnlyList<NativeLifeExperienceEquipmentReplacement>? lifeReplacements,
        NativeEquipmentQualificationProjection? verifiedClassEquipment)
    {
        NativeCharacterEquipmentComposition Reject(string code, string detail) =>
            new("invalid", null, [], [], [new(code, "equipment", detail)]);
        var resolver = new NativeEquipmentQualifications(catalog);
        if (alternatives is null || alternatives.Count > 100)
            return Reject("character-equipment-alternative-invalid", "Bounded alternative selections are required.");

        // A counted choice may grant several different targets under the
        // same authored grant ID. Distinguish its targets while rejecting
        // a replayed source occurrence across independently earned inputs.
        var lifeEntries = life.Qualifications
            .SelectMany(q => q.Provenance.Select(p => (Qualification: q, Provenance: p))).ToArray();
        var otherEntries = other.Qualifications
            .SelectMany(q => q.Provenance.Select(p => (Qualification: q, Provenance: p))).ToArray();
        if (verifiedClassEquipment is not null &&
            (verifiedClassEquipment.Status != "resolved" || verifiedClassEquipment.RulesetId != catalog.RulesetId ||
             verifiedClassEquipment.Fingerprint != catalog.Fingerprint))
            return Reject("class-equipment-input-invalid", "Earned class qualifications must match the verified catalog.");
        var classEntries = (verifiedClassEquipment?.Qualifications ?? [])
            .SelectMany(q => q.Provenance.Select(p => (Qualification: q, Provenance: p))).ToArray();
        var entries = lifeEntries.Concat(otherEntries).Concat(classEntries).ToArray();
        var lifeOccurrences = lifeEntries.Select(x => x.Provenance.SourceOccurrenceId)
            .ToHashSet(StringComparer.Ordinal);
        if (entries.Length > 1500 ||
            otherOccurrences.Any(lifeOccurrences.Contains) ||
            classEntries.Any(x => lifeOccurrences.Contains(x.Provenance.SourceOccurrenceId) ||
                otherOccurrences.Contains(x.Provenance.SourceOccurrenceId, StringComparer.Ordinal)) ||
            entries.GroupBy(x => x.Provenance.SourceOccurrenceId, StringComparer.Ordinal)
                .Any(g => g.Select(x => x.Provenance.SourceId).Distinct(StringComparer.Ordinal).Count() != 1) ||
            entries.Select(x => (x.Provenance.SourceOccurrenceId, x.Provenance.GrantId,
                x.Qualification.QualificationId)).Distinct().Count() != entries.Length)
            return Reject("character-equipment-occurrence-duplicate",
                "An equipment entitlement occurrence cannot be counted twice.");
        if (alternatives.Any(a => a is null || a.Provenance is null) ||
            alternatives.Select(a => (a.Provenance, a.OriginalQualificationId)).Distinct().Count() != alternatives.Count)
            return Reject("character-equipment-alternative-invalid", "One alternate selection per duplicate target is permitted.");

        // Source-local replacements are already reflected in the earned
        // qualifications. Retain their provenance history without applying
        // them again or offering their retired targets as new grants.
        var prior = lifeReplacements ?? [];
        if (prior.Count > 100 || prior.Any(r => r is null || r.Provenance is null ||
            r.OriginalQualificationId == r.ReplacementQualificationId ||
            !lifeEntries.Any(x => x.Provenance == r.Provenance &&
                x.Qualification.QualificationId == r.ReplacementQualificationId)) ||
            prior.Select(r => (r.Provenance, r.OriginalQualificationId)).Distinct().Count() != prior.Count)
            return Reject("character-equipment-history-invalid", "Source-local replacement history must match earned targets.");

        var qualifications = entries.GroupBy(x => x.Qualification.QualificationId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => new NativeEquipmentQualification(g.Key,
                g.First().Qualification.EquipmentCategory, g.Select(x => x.Provenance)
                    .OrderBy(p => p.SourceOccurrenceId, StringComparer.Ordinal)
                    .ThenBy(p => p.GrantId, StringComparer.Ordinal).ToArray()), StringComparer.Ordinal);
        var baseline = life with { Qualifications = qualifications.Values.ToArray() };
        var originalTools = qualifications.Values.Where(q => q.EquipmentCategory == "tool" && q.Provenance.Count(p => p.IsOrdinaryProficiency) > 1 &&
            catalog.TryGetById(q.QualificationId, out var type) && type?.Category == "equipment-type").ToArray();

        var used = new HashSet<(NativeEquipmentQualificationProvenance Provenance, string Target)>();
        var replacements = new List<NativeLifeExperienceEquipmentReplacement>(prior);
        var required = new List<NativeCharacterEquipmentDuplicateChoice>();
        var occupied = new HashSet<string>(StringComparer.Ordinal);
        bool IsUncoveredTool(string id) =>
            catalog.TryGetById(id, out var entity) && entity?.Category == "equipment-type" &&
            entity.Definition.TryGetProperty("equipmentCategory", out var category) &&
            category.ValueKind == System.Text.Json.JsonValueKind.String && category.GetString() == "tool" &&
            resolver.Covers(baseline, id).Proficient == false && !occupied.Contains(id);
        foreach (var original in originalTools.OrderBy(q => q.QualificationId, StringComparer.Ordinal))
        {
            var ordinary = original.Provenance.Where(p => p.IsOrdinaryProficiency).ToArray();
            var selected = alternatives.Where(a => a.OriginalQualificationId == original.QualificationId &&
                ordinary.Contains(a.Provenance)).ToArray();
            if (selected.Length >= ordinary.Length)
                return Reject("character-equipment-alternative-excess",
                    "One source must retain the original specific-tool proficiency.");
            foreach (var replacement in selected)
            {
                var id = replacement.ReplacementQualificationId;
                if (string.IsNullOrWhiteSpace(id) || !IsUncoveredTool(id) || !occupied.Add(id) ||
                    !used.Add((replacement.Provenance, original.QualificationId)))
                    return Reject("character-equipment-alternative-ineligible",
                        "A replacement must be a distinct native specific tool not already covered.");
                qualifications.Add(id, new(id, "tool", [replacement.Provenance]));
                replacements.Add(replacement);
            }
            var remaining = original.Provenance.Where(p => !used.Contains((p, original.QualificationId))).ToArray();
            qualifications[original.QualificationId] = original with { Provenance = remaining };
            foreach (var duplicate in remaining.Where(p => p.IsOrdinaryProficiency).Skip(1))
                required.Add(new(duplicate, original.QualificationId, []));
        }
        if (used.Count != alternatives.Count)
            return Reject("character-equipment-alternative-unknown", "A replacement must identify an exact duplicate specific-tool grant.");
        if (required.Count != 0)
        {
            var eligible = new List<string>();
            for (var offset = 0; ; offset += 100)
            {
                var page = catalog.Search(category: "equipment-type", offset: offset, limit: 100);
                eligible.AddRange(page.Items.Select(x => x.Id).Where(IsUncoveredTool));
                if (offset + page.Items.Length >= page.Total) break;
            }
            var choices = eligible.Order(StringComparer.Ordinal).ToArray();
            return new("needs-choices", null, replacements,
                required.Select(c => c with { EligibleQualificationIds = choices }).ToArray(), [],
                EstablishedEquipment: baseline with
                {
                    Status = "partial",
                    Qualifications = qualifications.Values.Where(q => q.EquipmentCategory != "tool")
                        .OrderBy(q => q.QualificationId, StringComparer.Ordinal).ToArray()
                });
        }
        return new("resolved", baseline with
        {
            Qualifications = qualifications.Values.OrderBy(q => q.QualificationId, StringComparer.Ordinal).ToArray()
        }, replacements, [], []);
    }
}
