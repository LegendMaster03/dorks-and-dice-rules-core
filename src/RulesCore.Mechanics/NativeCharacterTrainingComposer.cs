using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>
/// Independently earned Skill proficiency, not a rank allocation. Occurrence
/// identity must be stable and distinct across all character sources.
/// </summary>
public sealed record NativeCharacterSkillProficiencyGrant(
    string SourceId, string OccurrenceId, string SkillId);

public sealed record NativeCharacterSkillReplacement(
    string OccurrenceId, string OriginalSkillId, string ReplacementSkillId);

public sealed record NativeCharacterSkillDuplicateChoice(
    string OccurrenceId, string OriginalSkillId, IReadOnlyList<string> EligibleSkillIds);

public sealed record NativeSkillProficiencyComposition(
    string Status, IReadOnlyList<NativeCharacterSkillProficiencyGrant> Grants,
    IReadOnlyList<NativeCharacterSkillReplacement> Replacements,
    IReadOnlyList<NativeCharacterSkillDuplicateChoice> RequiredChoices,
    IReadOnlyList<NativeIssue> Issues);

public sealed record NativeCharacterTrainingComposition(
    string Status, IReadOnlyList<NativeCharacterSkillProficiencyGrant> SkillGrants,
    IReadOnlyList<NativeCharacterSkillReplacement> SkillReplacements,
    IReadOnlyList<NativeCharacterSkillDuplicateChoice> RequiredSkillChoices,
    NativeCompetencyGrantResult? Competencies,
    NativeCharacterProjection? Projection, IReadOnlyList<NativeIssue> Issues,
    NativeCharacterRequest? ComposedPrimary = null,
    NativeBardCharacterProjection? Bard = null);

/// <summary>Already verified saved artistic history, not a public request
/// DTO. Authorizes the exact composed primary as well as acquisition-time
/// history, source occurrence identities and Expertise selections.</summary>
public sealed record NativeVerifiedBardTraining(string CharacterId,
    NativeBardArtisticAdvancementState Artistic, INativeBardCharacterAuthority Authority,
    IReadOnlyDictionary<string, string>? ExpertiseSelections = null);

/// <summary>
/// Combine already-authorized class, inherent, acquired and Life Experience
/// training occurrences. The primary request carries ordinary check inputs,
/// not previously aggregated Skill proficiency or Competency levels.
/// Retired training fields are transport compatibility only; no source may
/// be counted twice.
/// </summary>
public static class NativeCharacterTrainingComposer
{
    public static NativeCharacterTrainingComposition Compose(
        NativeCatalogSnapshot catalog, NativeCharacterRequest primary,
        NativeLifeExperienceEarnedProjection life,
        IReadOnlyList<NativeCharacterSkillProficiencyGrant> otherSkills,
        IReadOnlyList<NativeCompetencyTrainingGrant> otherCompetencies,
        IReadOnlyDictionary<string, string> skillAlternatives,
        IReadOnlyDictionary<string, string> competencyAlternatives,
        NativeCompetencyDuplicateProficiencyPolicy duplicatePolicy,
        CancellationToken cancellationToken = default,
        NativeVerifiedBardTraining? bard = null)
    {
        NativeCharacterTrainingComposition Invalid(string code, string detail) =>
            new("invalid", [], [], [], null, null, [new(code, "training", detail)]);


        if (primary is null || life?.Grants is null || life.CompetencyGrants is null ||
            otherSkills is null || otherCompetencies is null ||
            skillAlternatives is null || competencyAlternatives is null ||
            otherSkills.Count + life.Grants.Count > 500 ||
            otherCompetencies.Count + life.CompetencyGrants.Count > 500 ||
            skillAlternatives.Count > 500 || competencyAlternatives.Count > 500 ||
            // This older composition endpoint separately projects Origin HP;
            // accepting already-composed Origin HP would award it twice.
            primary.OriginHitPointContribution is not null ||
            primary.EarnedCompetencyTraining is not null ||
            primary.EarnedSkillProficiencies is not null ||
            primary.Skills?.Any(p => p.Value is null || p.Value.Proficient) == true ||
            primary.Competencies?.Any(p => p.Value is null || p.Value.Ranks != 0) == true)
            return Invalid("training-composition-input-invalid",
                "Use bounded source occurrences and unaggregated primary training inputs.");

        // No ordinary training source may impersonate the separate verified
        // Bard history. This check precedes aggregation, which would erase
        // the grant occurrence identities.
        static bool Artistic(string? id) => id is not null &&
            (id.StartsWith("artistic-expression.bard.", StringComparison.Ordinal) ||
             id.StartsWith("artistic-technique.bard.", StringComparison.Ordinal) ||
             id.StartsWith("artistic-specialization.bard.", StringComparison.Ordinal) ||
             id.StartsWith("artistic-specialization-feature.bard.", StringComparison.Ordinal));
        if (otherSkills.Any(g => g is not null && Artistic(g.SourceId)) ||
            otherCompetencies.Any(g => g is not null && Artistic(g.SourceId)))
            return Invalid("bard-training-source-invalid", "Bard artistic grants must come from the verified artistic history.");
        if (bard is not null && (primary.Advancements is null || !primary.Advancements.Any(x =>
            x is not null && x.ClassId == "class.bard") || bard.Authority is null ||
            bard.Artistic is null || string.IsNullOrWhiteSpace(bard.CharacterId)))
            return Invalid("bard-training-binding-invalid", "A matching verified Bard class occurrence is required.");

        // The source-local Life Experiences resolver has already applied its
        // authorized internal duplicate selections. Do not re-award its old
        // original targets. Include target ID for multi-target benefit paths.
        var skills = otherSkills.Concat(life.Grants.Where(g => g.Kind == "skill-training")
            .Select(g => new NativeCharacterSkillProficiencyGrant(g.SourceId,
                "life:" + g.OccurrenceId + ":" + g.GrantPath + ":" + (g.OriginalTargetId ?? g.TargetId),
                g.TargetId))).ToArray();
        var skillComposition = ComposeSkillProficiencies(catalog, skills, skillAlternatives, cancellationToken);
        if (skillComposition.Status != "resolved")
            return new(skillComposition.Status, [], skillComposition.Replacements,
                skillComposition.RequiredChoices, null, null, skillComposition.Issues);
        var replacements = skillComposition.Replacements;
        var selected = replacements.ToDictionary(value => value.OccurrenceId,
            value => value.ReplacementSkillId, StringComparer.Ordinal);

        // Reuse the common explicit-level reducer. The old duplicate policy
        // and alternative map are accepted only as compatibility inputs;
        // neither can award an additional level or an alternate Competency.
        var competency = otherCompetencies.Concat(life.CompetencyGrants).ToArray();
        if (competency.Any(g => g is null || g.DuplicateProficiencyAlternativeCompetencyId is not null) ||
            competencyAlternatives.Keys.Any(key => !competency.Any(g => g.OccurrenceId == key)))
            return Invalid("training-competency-alternative-invalid",
                "Supply duplicate Competency choices once, against earned occurrences.");
        var combined = NativeCompetencyTraining.CombineValidated(catalog,
            competency.Select(g => g with
            {
                DuplicateProficiencyAlternativeCompetencyId = competencyAlternatives.GetValueOrDefault(g.OccurrenceId)
            }).ToArray(), duplicatePolicy);
        if (combined.Status != "resolved")
            return new(combined.Status, [], replacements, [], combined, null, combined.Issues);

        var skillMap = (primary.Skills ?? new Dictionary<string, NativeSkillTraining>())
            .ToDictionary(p => p.Key, p => p.Value with { Ranks = 0 }, StringComparer.Ordinal);
        foreach (var id in skills.Select(g => selected.GetValueOrDefault(g.OccurrenceId) ?? g.SkillId))
            skillMap[id] = (skillMap.GetValueOrDefault(id) ?? new()) with { Proficient = true };
        var competencyMap = (primary.Competencies ?? new Dictionary<string, NativeSkillTraining>())
            .ToDictionary(p => p.Key, p => p.Value with { Proficient = false }, StringComparer.Ordinal);
        foreach (var (id, training) in combined.Training)
            competencyMap[id] = (competencyMap.GetValueOrDefault(id) ?? new()) with
            { Ranks = training.Ranks, Proficient = training.Proficient };

        // Retain the exact detached request used for the numeric projection.
        // The owning host can verify and store it as the primary sheet input,
        // without re-awarding source entitlements or reverse-engineering check
        // modifiers. Alternate sheets resolve against this latest baseline.
        var composed = NativeCharacterSheetResolver.CopyMechanics(primary with
        { Skills = skillMap, Competencies = competencyMap });
        // Bard needs its exact history and Expertise authority during
        // projection, not a second set of manually allocated training.
        // Do not publish ComposedPrimary for this path: the ordinary public
        // projector cannot replay the verified artistic/Expertise binding.
        if (bard is not null)
        {
            var binding = NativeBardCharacterBinding.Project(catalog, bard.CharacterId, composed,
                bard.Artistic, bard.Authority, cancellationToken, bard.ExpertiseSelections);
            if (binding.Status != "resolved" || binding.Character is null)
                return new("invalid", skills, replacements, [], combined, null, binding.Issues, Bard: binding);
            return new("resolved", skills, replacements, [], combined, binding.Character,
                binding.Character.Issues, Bard: binding);
        }
        var projection = new NativeCharacterProjector(catalog).Project(composed, cancellationToken);
        // Composite Skill entitlements are valid, but the numeric kernel still
        // lacks a composite proficiency policy. Do not train the children or
        // silently override its unresolved numeric result.
        return new(projection.Status == "invalid" ? "invalid" : "resolved", skills,
            replacements, [], combined, projection, projection.Issues,
            projection.Status == "invalid" ? null : composed);
    }

    /// <summary>
    /// Common native Skill duplicate handling. The ordinary Sheet can consume
    /// already established originals while replacement choices remain open.
    /// Full composition retains its existing all-choices-resolved contract.
    /// </summary>
    public static NativeSkillProficiencyComposition ComposeSkillProficiencies(
        NativeCatalogSnapshot catalog,
        IReadOnlyList<NativeCharacterSkillProficiencyGrant> skills,
        IReadOnlyDictionary<string, string> skillAlternatives,
        CancellationToken cancellationToken = default,
        IReadOnlyCollection<string>? occupiedAdditional = null,
        bool retainIndependentSelections = false)
    {
        NativeSkillProficiencyComposition Invalid(string code, string detail) =>
            new("invalid", [], [], [], [new(code, "training", detail)]);
        bool SelectableSkill(string id) => IsSelectableSkill(catalog, id);
        if (skills is null || skillAlternatives is null || skills.Count > 500 ||
            skillAlternatives.Count > 500)
            return Invalid("training-composition-input-invalid", "Use bounded native Skill grant occurrences.");
        var occurrences = new HashSet<string>(StringComparer.Ordinal);
        if (skills.Any(g => !IsValidSkillGrant(catalog, g) || !occurrences.Add(g.OccurrenceId)))
            return Invalid("training-skill-occurrence-invalid",
                "Each distinct earned Skill occurrence must target a selectable native Skill.");

        var occupied = skills.Select(g => g.SkillId).ToHashSet(StringComparer.Ordinal);
        if (occupiedAdditional is not null) occupied.UnionWith(occupiedAdditional);
        var replacements = new List<NativeCharacterSkillReplacement>();
        var required = new List<NativeCharacterSkillDuplicateChoice>();
        var selectionIssues = new List<NativeIssue>();
        // Ordinary saved state may retain independent valid selections when
        // another submitted replacement is invalid. Conflicting submissions
        // to the same target are rejected together, not by dictionary order.
        var conflictingTargets = retainIndependentSelections
            ? skills.GroupBy(grant => grant.SkillId, StringComparer.Ordinal)
                .Select(group => (Count: group.Count(), Supplied: group
                    .Where(grant => skillAlternatives.ContainsKey(grant.OccurrenceId)).ToArray()))
                .Where(group => group.Supplied.Length < group.Count)
                .SelectMany(group => group.Supplied.Select(grant => skillAlternatives[grant.OccurrenceId]))
                .Where(target => ValidId(target) && SelectableSkill(target) && !occupied.Contains(target))
                .GroupBy(target => target, StringComparer.Ordinal)
                .Where(group => group.Count() > 1).Select(group => group.Key)
                .ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        var usedAlternatives = new HashSet<string>(StringComparer.Ordinal);
        var selected = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in skills.GroupBy(g => g.SkillId, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var entries = group.OrderBy(g => g.OccurrenceId, StringComparer.Ordinal).ToArray();
            var supplied = entries.Where(g => skillAlternatives.ContainsKey(g.OccurrenceId)).ToArray();
            var excess = supplied.Length > entries.Length - 1;
            if (excess && !retainIndependentSelections)
                return Invalid("training-skill-alternative-excess", "One proficiency must retain each original Skill.");
            foreach (var grant in supplied)
            {
                var alternative = skillAlternatives[grant.OccurrenceId];
                usedAlternatives.Add(grant.OccurrenceId);
                if (excess || !ValidId(alternative) || !SelectableSkill(alternative) ||
                    conflictingTargets.Contains(alternative) || !occupied.Add(alternative))
                {
                    var code = excess ? "training-skill-alternative-excess" : "training-skill-alternative-invalid";
                    var detail = excess ? "One proficiency must retain each original Skill." :
                        "A duplicate proficiency alternative must be a distinct unproficient native Skill.";
                    if (!retainIndependentSelections) return Invalid(code, detail);
                    selectionIssues.Add(new(code, grant.OccurrenceId, detail));
                    continue;
                }
                selected.Add(grant.OccurrenceId, alternative);
                replacements.Add(new(grant.OccurrenceId, grant.SkillId, alternative));
            }
            // Discovery is deterministic, but the owning application can
            // choose which actual duplicate occurrence receives the alternative.
            // Prefer an unselected original as the retained grant so a
            // rejected saved replacement remains visible on its own slot.
            foreach (var grant in entries.Where(g => !selected.ContainsKey(g.OccurrenceId))
                .OrderBy(g => retainIndependentSelections && skillAlternatives.ContainsKey(g.OccurrenceId)).Skip(1))
                required.Add(new(grant.OccurrenceId, grant.SkillId, []));
        }
        if (usedAlternatives.Count != skillAlternatives.Count)
        {
            if (!retainIndependentSelections)
                return Invalid("training-skill-alternative-unknown", "An alternative references an unknown occurrence.");
            foreach (var key in skillAlternatives.Keys.Where(key => !usedAlternatives.Contains(key)))
                selectionIssues.Add(new("training-skill-alternative-unknown", key,
                    "An alternative references an unknown occurrence."));
        }
        if (required.Count > 0)
        {
            var eligibleIds = new List<string>();
            for (var offset = 0; ; offset += 100)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = catalog.Search(null, "skill", offset, 100);
                eligibleIds.AddRange(page.Items.Select(entity => entity.Id)
                    .Where(id => SelectableSkill(id) && !occupied.Contains(id)));
                if (page.Items.Length < 100) break;
            }
            var eligible = eligibleIds.Order(StringComparer.Ordinal).ToArray();
            return new("needs-choices", skills, replacements, required.Select(choice =>
                choice with { EligibleSkillIds = eligible }).ToArray(), selectionIssues);
        }

        return new(selectionIssues.Count == 0 ? "resolved" : "needs-choices", skills, replacements, [], selectionIssues);
    }

    internal static bool IsValidSkillGrant(NativeCatalogSnapshot catalog, NativeCharacterSkillProficiencyGrant? grant) =>
        grant is not null && ValidId(grant.SourceId) && ValidId(grant.OccurrenceId) &&
        ValidId(grant.SkillId) && IsSelectableSkill(catalog, grant.SkillId);

    internal static bool IsSelectableSkill(NativeCatalogSnapshot catalog, string id) =>
        catalog.TryGetById(id, out var entity) && entity?.Category == "skill" &&
        (!entity.Definition.TryGetProperty("selectable", out var value) ||
            value.ValueKind != System.Text.Json.JsonValueKind.False);

    private static bool ValidId(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 512;
}
