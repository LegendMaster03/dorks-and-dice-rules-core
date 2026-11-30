using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Procedure-owned interpretation of Manufacturing initiation gates.
/// Exact recipe and knowledge authority remain outside the procedure.</summary>
internal static class NativeManufacturingQualifications
{
    internal const string FactKey = "manufacturing-qualification";
    internal static NativeCraftingRequirementDecision Knowledge(
        NativeCraftingScope scope, NativeCraftingRequirementOption requirement,
        IReadOnlyList<NativeCraftingParticipant> participants, NativeCraftingReference? reference,
        Func<NativeCraftingScope, NativeCraftingParticipant, IReadOnlyList<NativeCraftingRecipeKnowledgeEvidence>?>? knowledge)
    {
        if (reference is null || knowledge is null || !ValidOption(requirement)) return new(null);
        return Combine(requirement, participants.Select(actor => {
            var result = NativeCraftingRecipeKnowledge.Evaluate(reference, actor.CharacterId,
                actor.StateRevision, knowledge(scope, actor));
            // The participant evidence certifies the complete authorized
            // knowledge snapshot, including verified absence.
            return new NativeCraftingRequirementDecision(result.Known,
                result.Known is null ? null : result.EvidenceId ?? actor.EvidenceId);
        }).ToArray());
    }

    internal static NativeCraftingRequirementDecision Rarity(
        NativeCraftingScope scope, NativeCraftingRequirementOption requirement,
        IReadOnlyList<NativeCraftingParticipant> participants, NativeCraftingItemRarity? rarity)
    {
        if (rarity is null || requirement.RequiresProficiency ||
            requirement.Quantifier == NativeCraftingParticipantQuantifier.Collective)
            return new(null);
        return Combine(requirement, participants.Select(actor => {
            var result = NativeCompetencyTraining.CheckPrerequisite(scope.Catalog, actor.Competencies,
                new(requirement.SubjectId, Math.Max((int)rarity.Value, requirement.MinimumRanks)));
            return new NativeCraftingRequirementDecision(result.Satisfied,
                result.Satisfied is null ? null : actor.EvidenceId);
        }).ToArray());
    }

    internal static NativeCraftingRequirementDecision Access(
        NativeCraftingScope scope, NativeCraftingRequirementOption requirement,
        IReadOnlyList<NativeCraftingParticipant> participants, NativeCraftingRequirementOccurrenceContext occurrence)
    {
        if (!ValidOption(requirement)) return new(null);
        var expected = participants.Select(actor => new {
            Actor = actor, Id = OccurrenceId(occurrence, actor.CharacterId)
        }).ToArray();
        if (occurrence.Inputs.Any(input => input.Key != FactKey ||
            !expected.Any(e => e.Id == input.OccurrenceId))) return new(null);
        var results = expected.Select(e => NativeCraftingRecipeQualifications.VerifiedFact(requirement,
            participants, occurrence, FactKey, e.Id,
            JsonSerializer.SerializeToElement(new {
                recipe = scope.Recipe?.Reference, requirement.MechanicKey, requirement.SubjectId,
                e.Actor.StateRevision, character = e.Actor.CharacterId
            }), e.Actor.CharacterId)).ToArray();
        if (results.Any(r => r.Satisfied is null && r.RequiredInputs is not { Count: > 0 })) return new(null);
        var pending = results.SelectMany(r => r.RequiredInputs ?? []).ToArray();
        // Validate every independently assigned actor's evidence. Do not
        // short-circuit around malformed input for a second participant.
        if (pending.Length != 0) return new(null, RequiredInputs: pending);
        return Combine(requirement, results);
    }

    private static bool ValidOption(NativeCraftingRequirementOption option) =>
        option.MinimumRanks == 0 && !option.RequiresProficiency &&
        option.Quantifier is NativeCraftingParticipantQuantifier.Any or NativeCraftingParticipantQuantifier.All;

    private static NativeCraftingRequirementDecision Combine(NativeCraftingRequirementOption requirement,
        IReadOnlyList<NativeCraftingRequirementDecision> decisions)
    {
        if (decisions.Count == 0) return new(null);
        var decisive = requirement.Quantifier == NativeCraftingParticipantQuantifier.Any;
        var match = decisions.FirstOrDefault(d => d.Satisfied == decisive);
        if (match is not null) return match;
        if (decisions.Any(d => d.Satisfied is null)) return new(null);
        return decisions[0];
    }

    private static string OccurrenceId(NativeCraftingRequirementOccurrenceContext context, string actor) =>
        "manufacturing-qualification-" + Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {
                context.InvocationId, context.RequirementId, context.OccurrenceId, context.PhaseKey, actor
            })));
}
