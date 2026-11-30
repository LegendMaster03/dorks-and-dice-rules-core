namespace RulesCore.Mechanics;

/// <summary>Opt-in evaluation of the due set already selected by a procedure.
/// This is not a schedule. Pass the same independently derived checkpoints
/// returned by PlanRequirements, not arbitrary authored requirements or all
/// future checkpoints. Foundation remains the authority on applicability.</summary>
public static class NativeCraftingRecipeRequirements
{
    public static IReadOnlyList<NativeCraftingRequirementOutcome> EvaluateDue(
        NativeCraftingScope scope, IReadOnlyList<NativeCraftingRequirementCheckpoint> checkpoints)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(checkpoints);
        var outcomes = new List<NativeCraftingRequirementOutcome>();
        foreach (var checkpoint in checkpoints)
            foreach (var requirement in scope.Requirements.Where(r =>
                r.Phase == checkpoint.Phase && r.PhaseKey == checkpoint.PhaseKey &&
                (checkpoint.CompletionBoundary is null ||
                    CompletionDue(r, checkpoint.CompletionBoundary.Value))))
                outcomes.Add(scope.EvaluateRequirement(requirement.Id, checkpoint.Phase,
                    checkpoint.OccurrenceId, checkpoint.PhaseKey));
        return outcomes.ToArray();
    }

    /// <summary>Only a newly satisfied exact occurrence is eligible for the
    /// procedure's explicitly authored once-per-occurrence expenditure.
    /// This predicate never charges resources or overrides a failed gate.</summary>
    public static bool NewlySatisfied(NativeCraftingRequirementOutcome outcome) =>
        outcome.Satisfied == true && !outcome.PreviouslyCommitted;

    private static bool CompletionDue(NativeCraftingRequirement requirement,
        NativeCraftingCompletionKind boundary) =>
        requirement.Phase == NativeCraftingRequirementPhase.Completion &&
        (requirement.CompletionBoundary is { } explicitBoundary ? explicitBoundary == boundary :
            boundary is NativeCraftingCompletionKind.Batch or
                NativeCraftingCompletionKind.Invocation or NativeCraftingCompletionKind.Activity);
}
