using System.Security.Cryptography;
using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Explicit restoration recipe policy. Definitions classify matching
/// fragments; actual occurrence provenance is independently verified.</summary>
public sealed record NativeManufacturingRelicDefinition(string OriginId, bool MagicalResult,
    int RequiredFragments, IReadOnlyList<NativeCraftingReference> FragmentDefinitions,
    string MethodRequirementId, string KnowledgeRequirementId, string FacilityRequirementId,
    int HistoryDifficultyClass = 15, bool ConsumeFragmentsOnFailure = false,
    bool AllowManualHistoryCheck = false, string? ContributionKey = null);

/// <summary>Complete authoritative history for this restorer, recipe and
/// origin. A failed attempt is not erased by retaining its fragments.</summary>
public sealed record NativeManufacturingRelicHistory(bool PreviousAttemptFailed,
    int? AdditionalMatchingFragmentsSinceFailure);

internal static class NativeManufacturingRelic
{
    internal const string HistoryKey = "manufacturing-relic-history";
    internal const string CheckKey = "manufacturing-relic-history-check";
    internal sealed record Result(NativeCraftingStep? Failure, NativeCraftingMaterialPlan? Materials);

    internal static bool Valid(NativeManufacturingRelicDefinition rule) =>
        NativeCraftingQuirks.Id(rule.OriginId) && rule.RequiredFragments is >= 1 and <= 1000000 &&
        rule.FragmentDefinitions is { Count: > 0 and <= 128 } &&
        rule.FragmentDefinitions.All(NativeCraftingQuirks.ValidReference) &&
        rule.FragmentDefinitions.Distinct().Count() == rule.FragmentDefinitions.Count &&
        NativeCraftingQuirks.Id(rule.MethodRequirementId) && NativeCraftingQuirks.Id(rule.KnowledgeRequirementId) &&
        NativeCraftingQuirks.Id(rule.FacilityRequirementId) &&
        new[] { rule.MethodRequirementId, rule.KnowledgeRequirementId, rule.FacilityRequirementId }.Distinct().Count() == 3 &&
        rule.HistoryDifficultyClass is >= 1 and <= 100000 &&
        (rule.ContributionKey is null or "production");

    internal static bool ValidRecipe(NativeCraftingScope scope, NativeManufacturingRelicDefinition rule,
        IReadOnlyList<NativeCraftingMaterialRequirement> materials, NativeCraftingItemRarity? rarity)
    {
        if (materials.Count != 1 || rule.MagicalResult != (rarity is not null)) return false;
        var m = materials[0];
        var selector = m.Default;
        if (m.Id != "fragments" || m.Quantity != rule.RequiredFragments || m.RetainedQuantity != 0 ||
            m.Reusable || m.Alternatives is { Count: > 0 } ||
            selector.Definitions is null || !rule.FragmentDefinitions.ToHashSet().SetEquals(selector.Definitions) ||
            selector.ProvenanceIds is not { Count: 1 } || selector.ProvenanceIds[0] != rule.OriginId ||
            selector.Categories is not null || selector.SourceIds is not null ||
            selector.RequiredProperties is not null || selector.PropertyRequirements is not null) return false;
        bool Gate(string id, params string[] mechanics) =>
            scope.Requirements.Any(r => r.Id == id && r.Phase == NativeCraftingRequirementPhase.Initiation &&
                mechanics.Contains(r.Default.MechanicKey, StringComparer.Ordinal) &&
                r.Alternatives is not { Count: > 0 } && r.ContextualSubstitutions is not { Count: > 0 });
        return Gate(rule.MethodRequirementId, "competency", "skill-proficiency", "verified-fact") &&
            Gate(rule.KnowledgeRequirementId, "recipe-knowledge", "technique-knowledge") &&
            Gate(rule.FacilityRequirementId, "facility", "equipment", "tool");
    }

    internal static Result Resolve(NativeCraftingScope scope, NativeManufacturingRelicDefinition rule,
        NativeCraftingItemRarity? rarity, NativeCraftingMaterialPlan materials,
        IReadOnlyList<NativeCraftingMaterialAllocation> allocations, NativeCraftingRecipePoolPlan pools,
        string materialEvent, string costEvent, NativeManufacturingMaterialAuthority? authority)
    {
        Result Fail(string issue, NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved) =>
            new(new(status, issue, [], [], []), null);
        Result Pending(string issue, string key, string kind, string occurrence, NativeCraftingInputBinding binding) =>
            new(new(NativeCraftingPlanStatus.NeedsInput, issue, [], [], [new(key, kind, OccurrenceId: occurrence, Binding: binding)]), null);
        if (authority?.Facts is null || materials.Status != NativeCraftingPlanStatus.Resolved)
            return Fail("manufacturing-relic-provenance-unresolved");
        var actors = scope.ParticipantsForRole("crafter").Where(a => rule.ContributionKey is null ||
            scope.Contributors(rule.ContributionKey).Any(c => c.Role == "crafter" && c.CharacterId == a.CharacterId)).ToArray();
        if (actors.Length != 1) return Fail("manufacturing-relic-restorer-unresolved");
        var actor = actors[0];
        bool ActorQualified(NativeCraftingRequirementOutcome gate) => gate.Satisfied == true &&
            gate.ParticipantIds.Contains(actor.CharacterId, StringComparer.Ordinal) &&
            (gate.ParticipantIds.Count == 1 || gate.Option.Quantifier == NativeCraftingParticipantQuantifier.All);
        if (new[] { rule.MethodRequirementId, rule.KnowledgeRequirementId, rule.FacilityRequirementId }.Any(id =>
            !scope.InitiationOutcomes.Any(o => o.RequirementId == id && ActorQualified(o))))
            return Fail("manufacturing-relic-restorer-qualification-unresolved");

        int? rank = null;
        if (rule.MagicalResult)
        {
            var rarityGates = scope.InitiationOutcomes.Where(o => o.Option.MechanicKey == "magical-rarity" && ActorQualified(o)).ToArray();
            if (rarity is null || rarityGates.Length == 0) return Fail("manufacturing-relic-rarity-unresolved");
            rank = rarityGates.Min(o => NativeCompetencyRankNames.CapEffectiveLevel(
                actor.Competencies.GetValueOrDefault(o.Option.SubjectId)?.Ranks ?? 0));
        }
        NativeManufacturingRelicHistory? history = null;
        int? total = null;
        if (!rule.MagicalResult)
        {
            var attempt = Identity("attempt", materialEvent, costEvent, scope.Invocation.Id, actor.CharacterId);
            var historyOccurrence = attempt + "-history";
            var historyBinding = new NativeCraftingInputBinding("crafter", actor.CharacterId, rule.ContributionKey,
                new(MechanicalContext: JsonSerializer.SerializeToElement(new {
                    recipe = scope.Recipe!.Reference, rule.OriginId, rule.FragmentDefinitions,
                    actor.StateRevision, attempt, fact = "complete-committed-relic-history"
                })));
            var evidence = scope.GetInput(HistoryKey, historyOccurrence, historyBinding);
            if (evidence is null)
            {
                if (scope.IsInputOccurrenceCommitted(HistoryKey, historyOccurrence) ||
                    scope.InputOccurrences(HistoryKey).Any(i => i.OccurrenceId == historyOccurrence))
                    return Fail("manufacturing-relic-history-invalid");
                return Pending("manufacturing-relic-history-required", HistoryKey, "verified-relic-history", historyOccurrence, historyBinding);
            }
            if (evidence.Origin != NativeCraftingInputOrigin.VerifiedEvent || !NativeCraftingQuirks.Id(evidence.EventId) ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingRelicHistory>(evidence.Value, out history) ||
                history is null || history.AdditionalMatchingFragmentsSinceFailure is < 0 or > 1000000 ||
                (!history.PreviousAttemptFailed && history.AdditionalMatchingFragmentsSinceFailure is > 0))
                return Fail("manufacturing-relic-history-invalid");
            if (history.PreviousAttemptFailed && history.AdditionalMatchingFragmentsSinceFailure is null)
                return Fail("manufacturing-relic-retry-history-unresolved");
            if (history.PreviousAttemptFailed && history.AdditionalMatchingFragmentsSinceFailure == 0)
                return Fail("manufacturing-relic-additional-fragment-required", NativeCraftingPlanStatus.Ineligible);
            var checkOccurrence = attempt + "-history-check";
            var checkBinding = new NativeCraftingInputBinding("crafter", actor.CharacterId, rule.ContributionKey,
                new(MechanicalContext: JsonSerializer.SerializeToElement(new {
                    recipe = scope.Recipe.Reference, rule.OriginId, actor.StateRevision, attempt,
                    historyEvent = evidence.EventId, skill = "history", dc = rule.HistoryDifficultyClass
                })));
            var check = scope.GetInput(CheckKey, checkOccurrence, checkBinding);
            if (check is null)
            {
                if (scope.IsInputOccurrenceCommitted(CheckKey, checkOccurrence) ||
                    scope.InputOccurrences(CheckKey).Any(i => i.OccurrenceId == checkOccurrence))
                    return Fail("manufacturing-relic-check-invalid");
                return Pending("manufacturing-relic-history-check-required", CheckKey, "verified-history-check-total", checkOccurrence, checkBinding);
            }
            if ((check.Origin != NativeCraftingInputOrigin.VerifiedEvent &&
                    !(rule.AllowManualHistoryCheck && check.Origin == NativeCraftingInputOrigin.ManualAdjudication)) ||
                !NativeCraftingQuirks.Id(check.EventId) || check.Value.ValueKind != JsonValueKind.Number ||
                !check.Value.TryGetInt32(out var n) || n is < -1000000 or > 1000000)
                return Fail("manufacturing-relic-check-invalid");
            total = n;
        }
        // The merged helper reconstructs matching fragments from exact
        // holdings rather than trusting an aggregate caller fragment list.
        var attemptRequest = new NativeRelicAssemblyRequest(
            new(rule.OriginId, rule.MagicalResult, rarity?.ToString(), rank, [], true, true, true, rule.RequiredFragments),
            total, rule.HistoryDifficultyClass, history?.PreviousAttemptFailed ?? false,
            history?.AdditionalMatchingFragmentsSinceFailure);
        var resolved = NativeCraftingRecipeRelic.Resolve(scope, attemptRequest, rule.FragmentDefinitions, allocations, authority.Facts);
        if (resolved.Status != NativeCraftingPlanStatus.Resolved || resolved.Materials is null || resolved.Assembled is null)
            return Fail(resolved.Reasons.FirstOrDefault() ?? "manufacturing-relic-unresolved", resolved.Status);
        if (resolved.Assembled == true) return new(null, materials);
        // This is a resolved failed historical attempt, not a catastrophic
        // graduated production check. The consumer records the attempt and
        // later matching acquisitions in its authoritative history.
        if (rule.ConsumeFragmentsOnFailure && NativeManufacturingMaterials.Apply(scope, materials,
                new Dictionary<string, NativeCraftingProduct>(), [], [], authority, null) is null)
            return Fail("manufacturing-relic-fragment-disposition-unresolved");
        return new(new(NativeCraftingPlanStatus.Resolved, "manufacturing-relic-history-failed",
            rule.ConsumeFragmentsOnFailure ? materials.Resources : [], [], [],
            PoolSpends: pools.Spends, IntermediateUses: rule.ConsumeFragmentsOnFailure ? materials.IntermediateUses : [],
            Completion: NativeCraftingCompletionKind.Invocation), null);
    }

    private static string Identity(string kind, params string[] parts) =>
        "manufacturing-relic-" + kind + "-" +
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(parts)));
}
