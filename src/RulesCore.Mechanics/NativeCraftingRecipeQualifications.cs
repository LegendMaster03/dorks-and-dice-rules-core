using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Optional reusable qualification evaluations. A procedure chooses
/// its supported mechanic keys and uses these helpers from EvaluateRequirement.
/// No new qualification is implied by a recipe's description, and performance
/// modifiers remain separate from eligibility.</summary>
public static class NativeCraftingRecipeQualifications
{
    /// <summary>Evaluate native Skill proficiency, not a Skill rank or a
    /// performance total. The supplied cohort has already been filtered by
    /// Foundation for the effective role and applicable contributions.</summary>
    public static NativeCraftingRequirementDecision SkillProficiency(
        NativeCraftingScope scope, NativeCraftingRequirementOption requirement,
        IReadOnlyList<NativeCraftingParticipant> participants)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(requirement);
        ArgumentNullException.ThrowIfNull(participants);
        if (requirement.MinimumRanks != 0 ||
            requirement.Quantifier is not (NativeCraftingParticipantQuantifier.Any or NativeCraftingParticipantQuantifier.All) ||
            participants.Count == 0 ||
            !scope.Catalog.TryGetById(requirement.SubjectId, out var skill) || skill?.Category != "skill")
            return new(null);

        var effective = scope.ParticipantsForRole(requirement.ParticipantRole);
        var distinct = new HashSet<string>(StringComparer.Ordinal);
        var results = new List<(NativeCraftingParticipant Participant, bool? Qualified)>();
        foreach (var actor in participants)
        {
            if (actor is null || !Id(actor.EvidenceId) || !distinct.Add(actor.CharacterId) ||
                !effective.Any(p => p.CharacterId == actor.CharacterId &&
                    p.StateRevision == actor.StateRevision && p.EvidenceId == actor.EvidenceId) ||
                (requirement.ContributionKey is { } key && !scope.Contributors(key).Any(c =>
                    c.Role == requirement.ParticipantRole && c.CharacterId == actor.CharacterId)))
                return new(null);
            var projection = new NativeCharacterProjector(scope.Catalog).Project(actor.Character);
            bool? qualified = projection.Status != "invalid" &&
                projection.Values.TryGetValue(requirement.SubjectId + ".proficient", out var value) &&
                value.Status == "resolved" && value.Value is 0 or 1 ? value.Value == 1 : null;
            results.Add((actor, qualified));
        }

        // For group-wide decisions the outcome and invocation already retain
        // the entire independently verified cohort. Use an actual member's
        // evidence ID as the decision evidence, never a fabricated proof.
        if (requirement.Quantifier == NativeCraftingParticipantQuantifier.Any)
        {
            var qualifying = results.FirstOrDefault(r => r.Qualified == true);
            if (qualifying.Participant is not null) return new(true, qualifying.Participant.EvidenceId);
            return results.Any(r => r.Qualified is null) ? new(null) : new(false, results[0].Participant.EvidenceId);
        }
        var disqualified = results.FirstOrDefault(r => r.Qualified == false);
        if (disqualified.Participant is not null) return new(false, disqualified.Participant.EvidenceId);
        return results.Any(r => r.Qualified is null) ? new(null) : new(true, results[0].Participant.EvidenceId);
    }

    /// <summary>Resolve one independently verified boolean qualification fact
    /// (e.g. access to a specified facility/equipment, or a verified external
    /// capability). The compiled evaluator supplies the precise expected
    /// mechanical context and occurrence. The authority certifies the value;
    /// this helper does not interpret arbitrary external capabilities.
    /// Foundation has already claimed any evidence associated with the
    /// requirement occurrence; do not call scope.GetInput from an evaluator.</summary>
    public static NativeCraftingRequirementDecision VerifiedFact(
        NativeCraftingRequirementOption requirement,
        IReadOnlyList<NativeCraftingParticipant> participants,
        NativeCraftingRequirementOccurrenceContext occurrence,
        string inputKey, string inputOccurrence, JsonElement mechanicalContext,
        string? characterId = null,
        NativeCraftingInputOrigin allowedOrigin = NativeCraftingInputOrigin.VerifiedEvent)
    {
        ArgumentNullException.ThrowIfNull(requirement);
        ArgumentNullException.ThrowIfNull(participants);
        ArgumentNullException.ThrowIfNull(occurrence);
        if (!Id(inputKey) || !Id(inputOccurrence) || mechanicalContext.ValueKind != JsonValueKind.Object ||
            mechanicalContext.GetRawText().Length > 65536 || !Enum.IsDefined(allowedOrigin) ||
            (characterId is not null && !participants.Any(p => p.CharacterId == characterId)) ||
            (requirement.ContributionKey is { } key &&
                (characterId is null || !occurrence.Contributions.Any(c => c.Key == key &&
                    c.Role == requirement.ParticipantRole && c.CharacterId == characterId))))
            return new(null);
        var context = new NativeCraftingInputContext(occurrence.RequirementId,
            occurrence.OccurrenceId, occurrence.PhaseKey, mechanicalContext.Clone());
        var binding = new NativeCraftingInputBinding(
            characterId is null ? null : requirement.ParticipantRole, characterId,
            requirement.ContributionKey, context);
        var matches = occurrence.Inputs.Where(i => i.Key == inputKey &&
            i.OccurrenceId == inputOccurrence).ToArray();
        if (matches.Length == 0)
            return new(null, RequiredInputs: [new(inputKey, "qualification-fact",
                OccurrenceId: inputOccurrence, Binding: binding)]);
        if (matches.Length != 1) return new(null);
        var input = matches[0];
        if (input.InvocationId != occurrence.InvocationId || input.Origin != allowedOrigin ||
            !Id(input.EvidenceId) || input.ParticipantRole != binding.ParticipantRole ||
            input.CharacterId != binding.CharacterId || input.ContributionKey != binding.ContributionKey ||
            input.Context is not { } supplied || supplied.RequirementId != context.RequirementId ||
            supplied.RequirementOccurrenceId != context.RequirementOccurrenceId ||
            supplied.PhaseKey != context.PhaseKey || supplied.MechanicalContext is not { } suppliedMechanic ||
            !JsonElement.DeepEquals(suppliedMechanic, mechanicalContext) ||
            input.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return new(null);
        return new(input.Value.GetBoolean(), input.EvidenceId);
    }

    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 200;
}
