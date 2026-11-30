using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Compiled or source-validated learning policy. A policy is not
/// knowledge or permission to acquire a definition.</summary>
public sealed record NativeCraftingRecipeLearningPolicy(NativeCraftingReference Definition,
    string CompetencyId, int MinimumLevel, bool IsFundamental,
    IReadOnlyList<NativeRecipeAcquisitionKind> AllowedAcquisitions,
    string? RequiredSpecializationId = null);

/// <summary>Host-verified acquisition event, bound to the exact definition,
/// actor and actor revision. The host must independently verify source access,
/// event uniqueness and the event's actual acquisition entitlement.</summary>
public sealed record NativeCraftingRecipeAcquisitionEvidence(NativeCraftingReference Definition,
    string LearnerId, long LearnerRevision, NativeRecipeAcquisitionKind Acquisition,
    string EventId, string EvidenceId, bool? Authorized,
    string? InstructorId = null, long? InstructorRevision = null);

public sealed record NativeCraftingRecipeAcquisitionResult(
    string Status, bool? CanLearn, IReadOnlyList<string> Reasons,
    NativeCraftingRecipeKnowledgeEvidence? KnowledgeCandidate = null, string? EventId = null);

/// <summary>Verified acquisition planning. Reuses the established learning and
/// Competency gates and never commits knowledge, payment or an event receipt.
/// Persistence must atomically consume the event and recheck all revisions.</summary>
public static class NativeCraftingRecipeAcquisition
{
    public static NativeCraftingRecipeAcquisitionResult Evaluate(
        NativeCatalogSnapshot catalog, INativeCraftingAuthority authority,
        NativeCraftingVerifiedContext context, NativeCraftingRecipeLearningPolicy policy,
        NativeCraftingRecipeAcquisitionEvidence evidence,
        IReadOnlyList<NativeCraftingRecipeKnowledgeEvidence>? learnerKnowledge,
        IReadOnlyList<NativeCraftingRecipeKnowledgeEvidence>? instructorKnowledge = null,
        IReadOnlyCollection<string>? verifiedSpecializationIds = null,
        IReadOnlySet<string>? committedAcquisitionEvents = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(authority);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(evidence);
        NativeCraftingRecipeAcquisitionResult Unresolved(string reason) => new("unresolved", null, [reason]);
        NativeCraftingRecipeAcquisitionResult Denied(string reason) => new("ineligible", false, [reason]);

        if (context.RulesetId != catalog.RulesetId || context.Fingerprint != catalog.Fingerprint ||
            !Id(context.AuthorityEvidenceId) || !Id(policy.CompetencyId) ||
            policy.MinimumLevel < 0 || policy.MinimumLevel > NativeCompetencyRankNames.MaximumLevel ||
            policy.AllowedAcquisitions is not { Count: > 0 and <= 8 } ||
            policy.AllowedAcquisitions.Any(k => !Enum.IsDefined(k)) ||
            policy.AllowedAcquisitions.Distinct().Count() != policy.AllowedAcquisitions.Count ||
            !Enum.IsDefined(evidence.Acquisition) ||
            evidence.Definition != policy.Definition ||
            !Id(evidence.EventId) || !Id(evidence.EvidenceId) ||
            evidence.LearnerId != context.CharacterId || evidence.LearnerRevision != context.StateRevision ||
            !context.Participants.TryGetValue(evidence.LearnerId, out var learner) ||
            !ValidParticipant(learner, evidence.LearnerId, evidence.LearnerRevision, context))
            return Unresolved("invalid-recipe-acquisition-evidence");
        if (NativeCraftingRecipeKnowledge.Discover(authority, context, policy.Definition) is null)
            return Unresolved("recipe-definition-unavailable");
        if (committedAcquisitionEvents is null)
            return Unresolved("acquisition-event-history-unresolved");
        if (committedAcquisitionEvents.Contains(evidence.EventId))
            return Denied("recipe-acquisition-event-already-committed");
        if (evidence.Authorized is null) return Unresolved("learning-source-unresolved");
        if (evidence.Authorized == false) return Denied("learning-source-not-authorized");
        if (!policy.AllowedAcquisitions.Contains(evidence.Acquisition))
            return Denied("recipe-acquisition-path-not-permitted");

        var known = NativeCraftingRecipeKnowledge.Evaluate(policy.Definition,
            learner.CharacterId, learner.StateRevision, learnerKnowledge);
        if (known.Known is null) return Unresolved(known.Issue ?? "recipe-knowledge-unresolved");
        if (known.Known == true) return Denied("recipe-already-known");

        var learnerLevel = Level(catalog, learner, policy.CompetencyId);
        if (learnerLevel is null) return Unresolved("learner-level-unresolved");
        int? instructorLevel = null;
        bool? instructorKnows = null;
        if (evidence.Acquisition == NativeRecipeAcquisitionKind.Trainer)
        {
            if (!Id(evidence.InstructorId) || evidence.InstructorId == learner.CharacterId ||
                evidence.InstructorRevision is not long revision ||
                !context.Participants.TryGetValue(evidence.InstructorId!, out var instructor) ||
                !ValidParticipant(instructor, evidence.InstructorId!, revision, context))
                return Unresolved("instructor-evidence-unresolved");
            instructorLevel = Level(catalog, instructor, policy.CompetencyId);
            var instructorResult = NativeCraftingRecipeKnowledge.Evaluate(policy.Definition,
                instructor.CharacterId, instructor.StateRevision, instructorKnowledge);
            instructorKnows = instructorResult.Known;
        }
        else if (evidence.InstructorId is not null || evidence.InstructorRevision is not null)
            return Unresolved("unexpected-instructor-evidence");

        var result = NativeRecipeLearning.Evaluate(new(policy.CompetencyId,
            policy.Definition.DefinitionId, learnerLevel, policy.MinimumLevel,
            policy.IsFundamental, evidence.Acquisition, evidence.Authorized,
            instructorLevel, instructorKnows, policy.RequiredSpecializationId, verifiedSpecializationIds));
        if (result.CanLearn != true) return new(result.Status, result.CanLearn, result.Reasons);

        // Bound to the verified pre-commit state, not a fabricated next revision.
        return new("eligible", true, [],
            new(learner.CharacterId, learner.StateRevision, policy.Definition, evidence.EvidenceId),
            evidence.EventId);
    }

    private static int? Level(NativeCatalogSnapshot catalog, NativeCraftingParticipant actor, string competency)
    {
        // Check native membership even when the actor has no earned level.
        if (!catalog.TryGetById(competency, out var definition) || definition?.Category != "competency")
            return null;
        var level = actor.Competencies.GetValueOrDefault(competency)?.Ranks ?? 0;
        return level < 0 ? null : NativeCompetencyRankNames.CapEffectiveLevel(level);
    }

    private static bool ValidParticipant(NativeCraftingParticipant participant, string id, long revision,
        NativeCraftingVerifiedContext context) =>
        revision >= 0 && participant.CharacterId == id && participant.StateRevision == revision &&
        Id(participant.EvidenceId) && participant.Character.RulesetId == context.RulesetId &&
        participant.Character.Fingerprint == context.Fingerprint;

    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 160;
}
