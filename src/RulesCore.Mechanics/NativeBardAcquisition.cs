using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Payload stored under the existing generic per-occurrence/level
/// acquisition decision key. A zero Competency increment is a real decision.
/// Expertise uses stable ordinary occurrence-scoped choice keys.</summary>
public sealed record NativeBardAcquisitionOutcome(string ExpressionId,
    NativeBardArtisticLevelDecision Artistic, IReadOnlyDictionary<string, string> ExpertiseSelections);
public sealed record NativeBardAcquisitionHistory(string Status,
    NativeBardArtisticAdvancementState? Artistic = null,
    IReadOnlyDictionary<string, string>? ExpertiseSelections = null);
public sealed record NativeBardAcquisitionChoice(string Id, string Name, string Status);
public sealed record NativeBardAcquisitionDecision(string DecisionId, JsonElement Outcome);

/// <summary>Independently loaded server state; not a browser DTO.
/// ProposedPrimary is the ordinary verified target-level primary input with
/// all non-artistic training, no previously composed artistic grants, and
/// no speculative expenditure. PriorOutcomes are the existing authorized
/// immutable records from the exact class occurrence, not current choices.</summary>
public sealed record NativeBardAcquisitionContext(Guid CharacterId, long CharacterRevision,
    long? OriginRevision, Guid? ExistingOccurrenceId, string ProposedOccurrenceId,
    int TargetLevel, NativeCharacterRequest ProposedPrimary,
    IReadOnlyList<NativeBardAcquisitionOutcome> PriorOutcomes);
public sealed record NativeBardAcquisitionSelection(string? ExpressionId = null,
    string? TechniqueId = null, IReadOnlyDictionary<string, string>? ExpertiseSelections = null,
    string? SpecializationId = null);

public interface INativeBardAcquisitionAuthority
{
    // Verify actual owner, ordinary advancement eligibility/configuration,
    // exact target occurrence and level, all pre-acquisition training inputs,
    // previous receipts, their source revisions and the permitted selection.
    // A missing history at later levels is never authorization to reconstruct it.
    bool Authorizes(NativeBardAcquisitionContext context, NativeBardAcquisitionSelection selection);
}

/// <summary>Detached result with the same property names as the existing
/// Character Sheet CharacterResolvedAdvancementDecisions contract.
/// The host must commit the exact decisions with ordinary advancement,
/// options and HP gain under the saved revision. No health or magic plan.</summary>
public sealed record NativeBardAcquisitionPlan(long ExpectedCharacterRevision,
    long? ExpectedOriginRevision, string RulesetId, string Fingerprint, string ClassConceptKey,
    Guid? AdvancementOccurrenceId, int TargetLevel,
    IReadOnlyList<NativeBardAcquisitionDecision> Decisions, Guid ProposedOccurrenceId);
public sealed record NativeBardAcquisitionResult(string Status,
    NativeBardAcquisitionPlan? Plan = null, NativeBardCharacterProjection? Binding = null,
    IReadOnlyList<NativeBardAcquisitionChoice>? ExpressionOptions = null,
    IReadOnlyList<NativeBardTechniqueOption>? TechniqueOptions = null,
    IReadOnlyList<NativeSkillExpertiseChoice>? ExpertiseOptions = null,
    IReadOnlyList<NativeBardSpecializationOption>? SpecializationOptions = null);

public static class NativeBardAcquisition
{
    public const string DecisionId = "bard-artistic-advancement";
    private const string Bard = "class.bard";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Read only verified receipts; do not infer decisions from
    /// present training or the number of existing levels.</summary>
    public static NativeBardAcquisitionHistory Restore(NativeCatalogSnapshot catalog, string occurrenceId,
        IReadOnlyList<NativeBardAcquisitionOutcome> outcomes)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (outcomes is not { Count: >= 1 and <= 20 } ||
            outcomes.Any(o => o is null || o.Artistic is null || o.ExpertiseSelections is null))
            return new("history-unresolved");
        var ordered = outcomes.OrderBy(o => o.Artistic.BardLevel).ToArray();
        var initial = NativeBardArtisticAdvancement.Initialize(catalog, occurrenceId, ordered[0].ExpressionId);
        if (initial is null || ordered.Any(o => o.ExpressionId != initial.ExpressionId))
            return new("history-invalid");
        var expertise = new Dictionary<string, string>(StringComparer.Ordinal);
        var seenSkills = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < ordered.Length; i++)
        {
            var row = ordered[i];
            var level = i + 1;
            if (row.Artistic.BardLevel != level || row.ExpertiseSelections.Count != (level is 2 or 9 ? 2 : 0))
                return new("history-invalid");
            foreach (var (key, skill) in row.ExpertiseSelections)
                if (key != Key(occurrenceId, level, 1) && key != Key(occurrenceId, level, 2) ||
                    string.IsNullOrWhiteSpace(skill) || !NativeSkillProficiencyContribution.IsEligibleLeaf(catalog, skill) ||
                    !expertise.TryAdd(key, skill) || !seenSkills.Add(skill))
                    return new("history-invalid");
        }
        var state = initial with { Revision = ordered.Length,
            Levels = Array.AsReadOnly(ordered.Select(o => o.Artistic).ToArray()) };
        if (NativeBardArtisticAdvancement.ProjectTraining(catalog, state).Status != "resolved")
        {
            if (state.Levels.Any(row => row.BardLevel is 3 or 6 && row.TechniqueId is not null) &&
                initial.ExpressionId != NativeBardPainting.ExpressionId)
                return new("technique-history-review-required");
            // Earlier published Painting receipts did not contain a separate
            // specialization choice. Never infer one from a former Technique
            // or grant the character a replacement Technique automatically.
            if ((initial.ExpressionId == NativeBardPainting.ExpressionId || initial.ExpressionId == NativeBardSinging.ExpressionId || initial.ExpressionId == NativeBardCulinary.ExpressionId) &&
                state.Levels.Count >= 3 && state.Levels.All(row => row.SpecializationId is null))
                return new("specialization-history-review-required");
            return new("history-invalid");
        }
        return new("resolved", state, expertise);
    }

    private static string Key(string occurrence, int level, int slot) =>
        occurrence + ":expertise:" + level + ":" + slot;

    public static NativeBardAcquisitionResult Plan(NativeCatalogSnapshot catalog,
        NativeBardAcquisitionContext context, NativeBardAcquisitionSelection selection,
        INativeBardAcquisitionAuthority authority, CancellationToken ct = default) =>
        PlanCore(catalog, context, selection, authority, ct, null, null);

    /// <summary>Existing Bard decision planner with exact owner-restored
    /// prior class-track receipts. The pending level is not earned and
    /// cannot contribute to the pre-acquisition projection.</summary>
    public static NativeBardAcquisitionResult PlanWithRestoredRecipients(NativeCatalogSnapshot catalog,
        NativeBardAcquisitionContext context, NativeBardAcquisitionSelection selection,
        INativeBardAcquisitionAuthority authority, IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> verified,
        CancellationToken ct = default, NativeRestoredRecipientFeats? restoredFeats = null) =>
        PlanCore(catalog, context, selection, authority, ct, verified, restoredFeats);

    private static NativeBardAcquisitionResult PlanCore(NativeCatalogSnapshot catalog,
        NativeBardAcquisitionContext context, NativeBardAcquisitionSelection selection,
        INativeBardAcquisitionAuthority authority, CancellationToken ct,
        IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection>? verified, NativeRestoredRecipientFeats? restoredFeats)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(authority);
        ct.ThrowIfCancellationRequested();
        var primary = context.ProposedPrimary;
        if (context.CharacterId == Guid.Empty || context.CharacterRevision is < 0 or long.MaxValue ||
            context.OriginRevision is < 0 || context.TargetLevel is < 1 or > 20 ||
            !Guid.TryParseExact(context.ProposedOccurrenceId, "D", out var occurrence) || occurrence == Guid.Empty ||
            context.ExistingOccurrenceId is Guid existing && existing != occurrence ||
            context.ExistingOccurrenceId is null && context.TargetLevel != 1 ||
            primary is null || primary.RulesetId != catalog.RulesetId || primary.Fingerprint != catalog.Fingerprint ||
            primary.Advancements is null || context.PriorOutcomes is null ||
            context.PriorOutcomes.Count != context.TargetLevel - 1 ||
            selection.ExpertiseSelections?.Count > 2 ||
            primary.Advancements.Count(x => x is not null && x.ClassId == Bard) != 1 ||
            !primary.Advancements.Any(x => x is not null && x.ClassId == Bard &&
                x.OccurrenceId == context.ProposedOccurrenceId && x.Level == context.TargetLevel))
            return new("invalid-context");
        if (!catalog.TryGetById(Bard, out var bard) || bard is null ||
            bard.Definition.TryGetProperty("selectable", out var flag) && flag.ValueKind == JsonValueKind.False)
            return new("class-not-selectable");
        if (!authority.Authorizes(context, selection)) return new("unauthorized");
        NativeRecipientGrantResolution? restored = null;
        if (verified is not null || restoredFeats is not null)
        {
            if (NativeRecipientFeatAcquisition.Combine(catalog, context.CharacterId, context.CharacterRevision,
                    verified ?? [], restoredFeats) is not { } scopes ||
                (verified ?? []).Any(v => !primary.Advancements.Any(track => track is not null &&
                track.ClassId == v.ClassId && track.OccurrenceId == v.ClassOccurrenceId &&
                track.Level == v.ClassLevel + (track.OccurrenceId == context.ProposedOccurrenceId ? 1 : 0))) ||
                NativeCompanionRecipientBinding.ReadAcquisitions(catalog, context.CharacterId, context.CharacterRevision,
                    scopes) is not { } acquired)
                return new("recipient-acquisition-history-review-required");
            restored = NativeCompanionRecipientBinding.ResolveIndependentCharacter(context.CharacterId.ToString("D"), acquired);
        }

        NativeBardArtisticAdvancementState? state;
        IReadOnlyDictionary<string, string> previousExpertise;
        if (context.TargetLevel == 1)
        {
            previousExpertise = new Dictionary<string, string>();
            if (selection.ExpressionId is null)
            {
                if (!catalog.TryGetById(NativeBardArtisticChoices.RuleId, out var rule) || rule is null ||
                    !rule.Definition.TryGetProperty("expressionIds", out var ids) || ids.ValueKind != JsonValueKind.Array)
                    return new("expression-unavailable");
                var options = new List<NativeBardAcquisitionChoice>();
                foreach (var id in ids.EnumerateArray())
                    if (id.ValueKind == JsonValueKind.String && id.GetString() is string expressionId &&
                        NativeBardArtisticAdvancement.TryTraining(catalog, expressionId, out _, out _) &&
                        catalog.TryGetById(expressionId, out var expression) && expression is not null)
                        options.Add(new(expressionId, expression.Name, "eligible"));
                return new("choice-required", ExpressionOptions: options);
            }
            state = NativeBardArtisticAdvancement.Initialize(catalog, context.ProposedOccurrenceId, selection.ExpressionId);
            if (state is null) return new("expression-invalid");
        }
        else
        {
            var previous = Restore(catalog, context.ProposedOccurrenceId, context.PriorOutcomes);
            if (previous.Status != "resolved" || previous.Artistic is null || previous.ExpertiseSelections is null)
                return new(previous.Status);
            state = previous.Artistic;
            previousExpertise = previous.ExpertiseSelections;
            if (selection.ExpressionId is not null && selection.ExpressionId != state.ExpressionId)
                return new("expression-immutable");
        }

        // Ordinary projection derives the exact applicable pre-acquisition
        // training including grants from earlier Bard levels. Do not accept
        // caller-authored levels/proficiency, or treat missing input as zero.
        var priorTraining = NativeBardArtisticAdvancement.ProjectTraining(catalog, state);
        if (priorTraining.Status != "resolved" ||
            !NativeBardArtisticAdvancement.TryTraining(catalog, state.ExpressionId, out var kind, out var trainingId) ||
            trainingId is null)
            return new("training-unresolved");
        if (primary.EarnedSkillProficiencies?.Any(g => g is null || Artistic(g.SourceId, g.OccurrenceId)) == true ||
            primary.EarnedCompetencyTraining?.Any(g => g is null || Artistic(g.SourceId, g.OccurrenceId)) == true ||
            primary.SelectedOptions?.Any(id => id is not null && Artistic(id, "")) == true)
            return new("training-already-composed");
        bool Artistic(string sourceId, string occurrenceId) =>
            sourceId.StartsWith("artistic-expression.bard.", StringComparison.Ordinal) ||
            sourceId.StartsWith("artistic-technique.bard.", StringComparison.Ordinal) ||
            sourceId.StartsWith("artistic-specialization.bard.", StringComparison.Ordinal) ||
            sourceId.StartsWith("artistic-specialization-feature.bard.", StringComparison.Ordinal) ||
            occurrenceId.StartsWith(context.ProposedOccurrenceId + ":artistic-training:", StringComparison.Ordinal);

        if (kind == "competency" && primary.Competencies is null || kind == "skill" && primary.Skills is null)
            return new("training-unresolved");
        // Make the specific known training identity explicit for the ordinary
        // projector. This adds no training, only the default untrained input.
        var skills = primary.Skills?.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        var competencies = primary.Competencies?.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        if (kind == "skill") skills!.TryAdd(trainingId, new());
        else competencies!.TryAdd(trainingId, new());
        primary = primary with { Skills = skills, Competencies = competencies };
        var beforeInputs = primary with
        {
            EarnedSkillProficiencies = (primary.EarnedSkillProficiencies ?? []).Concat(priorTraining.SkillGrants).ToArray(),
            EarnedCompetencyTraining = (primary.EarnedCompetencyTraining ?? []).Concat(priorTraining.CompetencyGrants).ToArray()
        };
        var projector = new NativeCharacterProjector(catalog);
        var before = restored is null ? projector.Project(beforeInputs, ct) :
            projector.ProjectWithRecipientGrants(beforeInputs, context.CharacterId.ToString("D"), restored, ct: ct);
        if (before.Status == "invalid") return new("training-unresolved");
        var numeric = before.Values.GetValueOrDefault(trainingId + (kind == "competency" ? ".level" : ".proficient"));
        if (numeric is not { Status: "resolved", Value: int value }) return new("training-unresolved");
        if (kind == "skill" && value is not (0 or 1)) return new("training-unresolved");
        var advanced = NativeBardArtisticAdvancement.Advance(catalog, state, state.Revision, context.TargetLevel,
            kind == "competency" ? value : null, kind == "skill" ? value == 1 : null, selection.TechniqueId, selection.SpecializationId);
        if (advanced.Status != "resolved" || advanced.State is null)
            return new(advanced.Status, TechniqueOptions: advanced.TechniqueOptions, SpecializationOptions: advanced.SpecializationOptions);

        // Verify actual new Expertise against the ordinary proposed projection.
        // A milestone requires exactly its two new slots; earlier choices are
        // immutable and were independently checked by the trusted receipt reader.
        var supplied = selection.ExpertiseSelections ?? new Dictionary<string, string>();
        var level = context.TargetLevel;
        var keys = level is 2 or 9 ? new[] { Key(context.ProposedOccurrenceId, level, 1),
            Key(context.ProposedOccurrenceId, level, 2) } : Array.Empty<string>();
        if (supplied.Keys.Any(k => !keys.Contains(k, StringComparer.Ordinal)) ||
            supplied.Values.Any(string.IsNullOrWhiteSpace)) return new("expertise-invalid");
        var all = previousExpertise.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        foreach (var (key, skill) in supplied) all.Add(key, skill);
        var binding = verified is null && restoredFeats is null ? NativeBardCharacterBinding.Project(catalog, context.CharacterId.ToString("D"),
            primary, advanced.State, new DerivedBindingAuthority(), ct, all) :
            NativeBardCharacterBinding.ProjectWithRestoredRecipients(catalog, context.CharacterId.ToString("D"),
                context.CharacterRevision, primary, advanced.State, new DerivedBindingAuthority(), verified ?? [], ct, all, occurrence, restoredFeats);
        if (binding.Status != "resolved" || binding.Character is null) return new("projection-unresolved", Binding: binding);
        var choices = binding.Character.ExpertiseChoices ?? [];
        if (choices.Any(c => c.ClassLevel < level && c.Status != "resolved"))
            return new("previous-expertise-unresolved", ExpertiseOptions: choices);
        if (keys.Length > 0 && (supplied.Count != 2 ||
            choices.Count(c => c.ClassLevel == level && c.Status == "resolved") != 2))
            return new("choice-required", ExpertiseOptions: choices.Where(c => c.ClassLevel == level).ToArray());
        var outcome = new NativeBardAcquisitionOutcome(state.ExpressionId, advanced.State.Levels[^1],
            supplied.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal));
        var decisions = new List<NativeBardAcquisitionDecision>
        {
            new(DecisionId, JsonSerializer.SerializeToElement(outcome, Json))
        };
        // Publish a reusable source grant as an immutable acquisition decision.
        // The consumer transports the identity, never the method list or a
        // class-specific inference from an artistic selection.
        if (level == 1)
        {
            if (binding.MethodGrant is not { } grant)
                return new("method-grant-unresolved");
            decisions.Add(new(NativeCastingMethodGrantOccurrence.DecisionId,
                JsonSerializer.SerializeToElement(grant, Json)));
        }
        var spellGrants = (binding.Character?.EarnedSpellAcquisitionGrants ?? [])
            .Where(grant => grant.TargetOccurrenceId == context.ProposedOccurrenceId && grant.TargetClassId == Bard &&
                grant.GrantedAtClassLevel == level).ToArray();
        if (spellGrants.Length > 0)
            decisions.Add(new(NativeSpellAcquisitionGrantOccurrence.DecisionId,
                JsonSerializer.SerializeToElement(new NativeSpellAcquisitionGrantDecision(spellGrants), Json)));
        return new("resolved", new(context.CharacterRevision, context.OriginRevision,
            catalog.RulesetId, catalog.Fingerprint, Bard, context.ExistingOccurrenceId,
            level, decisions, occurrence), binding);
    }

    // This private adapter is reachable only after the independent context
    // authority has accepted the exact inputs and the planner derives and
    // validates the candidate. Never register a permissive production provider.
    private sealed class DerivedBindingAuthority : INativeBardCharacterAuthority
    {
        public bool Authorizes(string characterId, NativeCharacterRequest primary,
            NativeBardArtisticAdvancementState artistic) => true;
        public bool AuthorizesExpertise(string characterId, NativeCharacterRequest primary,
            NativeBardArtisticAdvancementState artistic, IReadOnlyDictionary<string, string> selections) => true;
    }
}
