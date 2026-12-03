using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>
/// A durable decision about a single actual class level. A skipped increment
/// remains recorded; it must not be re-evaluated against later training.
/// TrainingBefore is an authoritative occurrence-time input, not an entitlement.
/// </summary>
public sealed record NativeBardArtisticLevelDecision(
    int BardLevel, int? CompetencyLevelBefore, bool? SkillProficientBefore,
    int CompetencyIncrement, string? TechniqueId, string? SpecializationId = null);

public sealed record NativeBardArtisticAdvancementState(
    string ClassOccurrenceId, string ExpressionId, long Revision,
    IReadOnlyList<NativeBardArtisticLevelDecision> Levels);

public sealed record NativeBardArtisticAdvanceResult(string Status,
    NativeBardArtisticAdvancementState? State = null,
    IReadOnlyList<NativeBardTechniqueOption>? TechniqueOptions = null,
    string? Reason = null, IReadOnlyList<NativeBardSpecializationOption>? SpecializationOptions = null);

public sealed record NativeBardArtisticTrainingProjection(string Status,
    IReadOnlyList<NativeCompetencyTrainingGrant> CompetencyGrants,
    IReadOnlyList<NativeCharacterSkillProficiencyGrant> SkillGrants,
    IReadOnlyList<string> TechniqueIds, string? Reason = null, string? SpecializationId = null);

/// <summary>
/// Host-owned transition candidate for the independent Bard baseline.
/// The host must verify the character's class occurrence, actual attained
/// level, training before the event, selected Expression and saved revision.
/// Neither a client assertion nor this result authorizes class advancement.
/// Persist accepted decisions atomically with the character advancement.
/// </summary>
public static class NativeBardArtisticAdvancement
{
    internal static bool TryTraining(NativeCatalogSnapshot catalog, string expressionId,
        out string? kind, out string? id)
    {
        kind = id = null;
        if (string.IsNullOrWhiteSpace(expressionId) ||
            !catalog.TryGetById(NativeBardArtisticChoices.RuleId, out var rule) ||
            rule?.Category != "rule" ||
            !rule.Definition.TryGetProperty("expressionIds", out var options) ||
            options.ValueKind != JsonValueKind.Array ||
            !options.EnumerateArray().Any(e => e.ValueKind == JsonValueKind.String && e.GetString() == expressionId) ||
            !catalog.TryGetById(expressionId, out var expression) ||
            expression?.Category != "artistic-expression" ||
            !expression.Definition.TryGetProperty("training", out var training) ||
            training.ValueKind != JsonValueKind.Object ||
            !training.TryGetProperty("kind", out var k) || k.ValueKind != JsonValueKind.String ||
            !training.TryGetProperty("id", out var i) || i.ValueKind != JsonValueKind.String)
            return false;
        kind = k.GetString();
        id = i.GetString();
        return (kind is "competency" or "skill") && id is not null &&
            catalog.TryGetById(id, out var definition) && definition?.Category == kind;
    }

    /// <summary>
    /// Initialize an empty candidate for a newly authorized Bard occurrence.
    /// Host must enforce create-once and save only alongside the first accepted
    /// level; this operation is not a reset or Expression-switch mechanism.
    /// </summary>
    public static NativeBardArtisticAdvancementState? Initialize(
        NativeCatalogSnapshot catalog, string classOccurrenceId, string expressionId)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (string.IsNullOrWhiteSpace(classOccurrenceId) || classOccurrenceId.Length > 100 ||
            !TryTraining(catalog, expressionId, out _, out _))
            return null;
        return new(classOccurrenceId, expressionId, 0, []);
    }

    public static NativeBardArtisticAdvanceResult Advance(
        NativeCatalogSnapshot catalog, NativeBardArtisticAdvancementState state,
        long expectedRevision, int actualNextBardLevel, int? competencyLevelBefore,
        bool? skillProficientBefore, string? selectedTechniqueId = null, string? selectedSpecializationId = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(state);
        if (expectedRevision != state.Revision)
            return new("stale-revision", Reason: "The saved artistic advancement revision changed.");
        var checkedState = ProjectTraining(catalog, state);
        if (checkedState.Status != "resolved")
            return new("invalid-state", Reason: checkedState.Reason);
        if (actualNextBardLevel != state.Levels.Count + 1 || actualNextBardLevel is < 1 or > 20)
            return new("invalid-level", Reason: "Advance one actual class level at a time.");
        if (!TryTraining(catalog, state.ExpressionId, out var kind, out _))
            return new("unresolved", Reason: "Expression training is unavailable.");
        if (kind == "competency" && (competencyLevelBefore is null or < 0 or > 6 || skillProficientBefore is not null) ||
            kind == "skill" && (skillProficientBefore is null || competencyLevelBefore is not null))
            return new("training-required", Reason: "Supply the applicable verified pre-occurrence training.");
        var specialization = NativeBardSpecializationChoices.Evaluate(catalog, state.ExpressionId,
            actualNextBardLevel, competencyLevelBefore, skillProficientBefore, selectedSpecializationId);
        if (specialization.Status is not ("resolved" or "choice-required"))
            return new(specialization.Status, SpecializationOptions: specialization.Options);
        var increment = kind == "competency"
            ? NativeBardIndependentMechanics.ArtisticCompetencyIncrement(actualNextBardLevel, competencyLevelBefore!.Value) : 0;
        var choices = NativeBardArtisticChoices.Evaluate(catalog, actualNextBardLevel,
            state.ExpressionId, PriorChoices(state.Levels), competencyLevelBefore,
            kind == "skill" && actualNextBardLevel == 1 ? true : skillProficientBefore);
        if (choices.Status is "not-a-selection-milestone" or "repertoire-exhausted")
        {
            if (selectedTechniqueId is not null)
                return new("invalid-technique", Reason: "This level grants no technique selection.");
        }
        else
        {
            if (choices.Status != "choices-available")
                return new(choices.Status, TechniqueOptions: choices.Options, Reason: choices.Reason,
                    SpecializationOptions: specialization.Options);
            if (selectedTechniqueId is null)
                return new("choice-required", TechniqueOptions: choices.Options, SpecializationOptions: specialization.Options);
            if (!choices.Options.Any(o => o.Id == selectedTechniqueId && o.Status == "eligible"))
                return new("invalid-technique", TechniqueOptions: choices.Options,
                    Reason: "The selected technique is not eligible at this occurrence.", SpecializationOptions: specialization.Options);
        }
        if (specialization.Status == "choice-required")
            return new("choice-required", TechniqueOptions: choices.Options, SpecializationOptions: specialization.Options);
        var decision = new NativeBardArtisticLevelDecision(actualNextBardLevel,
            competencyLevelBefore, skillProficientBefore, increment, selectedTechniqueId, selectedSpecializationId);
        return new("resolved", state with
        {
            Revision = state.Revision + 1,
            Levels = Array.AsReadOnly(state.Levels.Append(decision).ToArray())
        });
    }

    /// <summary>
    /// Revalidate recorded decisions against the pinned catalog and project
    /// existing native earned-training transport shapes. No current training
    /// input is used, so a skipped grant can never become a later entitlement.
    /// A host must keep the authoritative state, bind it to the catalog
    /// revision and reject fabricated history before consuming this projection.
    /// </summary>
    public static NativeBardArtisticTrainingProjection ProjectTraining(
        NativeCatalogSnapshot catalog, NativeBardArtisticAdvancementState state)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(state);
        NativeBardArtisticTrainingProjection Invalid(string reason) =>
            new("invalid", [], [], [], reason);
        if (string.IsNullOrWhiteSpace(state.ClassOccurrenceId) || state.ClassOccurrenceId.Length > 100 ||
            state.Levels is null || state.Levels.Count > 20 || state.Revision != state.Levels.Count ||
            !TryTraining(catalog, state.ExpressionId, out var kind, out var id))
            return Invalid("Invalid class occurrence, revision or Expression.");
        var competencies = new List<NativeCompetencyTrainingGrant>();
        var skills = new List<NativeCharacterSkillProficiencyGrant>();
        var techniques = new List<string>();
        string? specializationId = null;
        var prior = new List<NativeBardTechniqueOccurrence>();
        for (var index = 0; index < state.Levels.Count; index++)
        {
            var row = state.Levels[index];
            if (row is null || row.BardLevel != index + 1 ||
                (kind == "competency" && (row.CompetencyLevelBefore is null or < 0 or > 6 ||
                    row.SkillProficientBefore is not null)) ||
                (kind == "skill" && (row.SkillProficientBefore is null || row.CompetencyLevelBefore is not null)))
                return Invalid("Incomplete or invalid occurrence-time training.");
            var specialization = NativeBardSpecializationChoices.Evaluate(catalog, state.ExpressionId,
                row.BardLevel, row.CompetencyLevelBefore, row.SkillProficientBefore, row.SpecializationId);
            if (specialization.Status != "resolved") return Invalid("Specialization history is missing or invalid at its recorded occurrence.");
            if (row.SpecializationId is not null)
            {
                if (specializationId is not null) return Invalid("Multiple specialization selections.");
                specializationId = row.SpecializationId;
            }
            var expected = kind == "competency"
                ? NativeBardIndependentMechanics.ArtisticCompetencyIncrement(row.BardLevel, row.CompetencyLevelBefore!.Value) : 0;
            if (row.CompetencyIncrement != expected)
                return Invalid("Recorded Competency decision does not match the approved milestone.");
            var choices = NativeBardArtisticChoices.Evaluate(catalog, row.BardLevel,
                state.ExpressionId, prior, row.CompetencyLevelBefore, row.SkillProficientBefore);
            if (choices.Status is "not-a-selection-milestone" or "repertoire-exhausted")
            {
                if (row.TechniqueId is not null) return Invalid("Technique recorded outside its milestone.");
            }
            else
            {
                if (choices.Status != "choices-available" ||
                    !choices.Options.Any(o => o.Id == row.TechniqueId && o.Status == "eligible"))
                    return Invalid("Technique history is not eligible at its recorded occurrence.");
                prior.Add(new(row.BardLevel, row.TechniqueId!));
                techniques.Add(row.TechniqueId!);
            }
            var occurrenceId = state.ClassOccurrenceId + ":artistic-training:" + row.BardLevel;
            if (expected == 1)
                competencies.Add(new(state.ExpressionId, occurrenceId, id!, Ranks: 1));
            if (kind == "skill" && row.BardLevel == 1 && row.SkillProficientBefore == false)
                skills.Add(new(state.ExpressionId, occurrenceId, id!));
        }
        return new("resolved", competencies.AsReadOnly(), skills.AsReadOnly(), techniques.AsReadOnly(), SpecializationId: specializationId);
    }

    private static NativeBardTechniqueOccurrence[] PriorChoices(
        IReadOnlyList<NativeBardArtisticLevelDecision> levels) =>
        levels.Where(r => r.TechniqueId is not null)
            .Select(r => new NativeBardTechniqueOccurrence(r.BardLevel, r.TechniqueId!)).ToArray();
}
