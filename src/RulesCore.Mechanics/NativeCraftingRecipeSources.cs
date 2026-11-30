using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Decode native and authorized table-defined recipe data into the
/// same Foundation representation. Authorization and source retrieval remain
/// with the existing host. This helper introduces no source store, namespace,
/// registration mechanism or campaign permission policy.</summary>
public static class NativeCraftingRecipeSources
{
    public static NativeCraftingRecipe? ReadAuthorized(NativeCraftingReference requested,
        JsonElement exactSourceData, Func<NativeCraftingRecipe, bool> validateCompiledPolicy)
    {
        ArgumentNullException.ThrowIfNull(validateCompiledPolicy);
        if (!ReferenceValid(requested) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipe>(exactSourceData, out var recipe) ||
            recipe is null || recipe.Reference != requested || !Id(recipe.ProcedureId) ||
            !Enum.IsDefined(recipe.Kind) || recipe.Parameters is null || recipe.Parameters.Count > 128 ||
            recipe.Requirements is null || recipe.Requirements.Count > 128 ||
            recipe.Requirements.Any(r => !ValidRequirement(r)) ||
            recipe.Requirements.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != recipe.Requirements.Count ||
            !validateCompiledPolicy(recipe))
            return null;
        return recipe;
    }

    /// <summary>Table decision translation using the existing general decision
    /// envelope. Independently authorized exact revision retrieval and scope
    /// access are mandatory; strings inside the decision are not proof.
    /// The host decides the target kind convention and supersession policy.</summary>
    public static NativeCraftingRecipe? ReadTableDecision(NativeCraftingReference requested,
        NativeTableDecisionScope trustedScope, NativeTableDecisionTarget trustedTarget,
        NativeTableRuleDecision decision,
        Func<NativeTableRuleDecision, NativeTableDecisionScope, NativeCraftingReference, bool> authorizeExact,
        Func<NativeCraftingRecipe, bool> validateCompiledPolicy)
    {
        ArgumentNullException.ThrowIfNull(authorizeExact);
        ArgumentNullException.ThrowIfNull(validateCompiledPolicy);
        if (!ReferenceValid(requested) || trustedScope is null || trustedTarget is null || decision is null ||
            !Id(trustedScope.Kind) || !Id(trustedScope.Id) || !Id(trustedTarget.Kind) ||
            trustedTarget.Id != requested.DefinitionId ||
            decision.Scope != trustedScope || decision.Target != trustedTarget ||
            !Id(decision.Id) || decision.Authority is null || !Id(decision.Authority.ActorId) ||
            !Id(decision.Authority.AuthorizationEvidenceId) ||
            !authorizeExact(decision, trustedScope, requested))
            return null;
        return ReadAuthorized(requested, decision.EffectiveOutcome, validateCompiledPolicy);
    }

    private static bool ValidRequirement(NativeCraftingRequirement? requirement) =>
        requirement is not null && Id(requirement.Id) && !requirement.Id.Contains('/') &&
        Enum.IsDefined(requirement.Phase) && ValidOption(requirement.Default) &&
        (requirement.PhaseKey is null || Id(requirement.PhaseKey)) &&
        (requirement.CompletionBoundary is null || Enum.IsDefined(requirement.CompletionBoundary.Value)) &&
        (requirement.Alternatives is null || requirement.Alternatives.Count <= 32 &&
            requirement.Alternatives.All(p => Id(p.Key) && p.Key != "default" && ValidOption(p.Value))) &&
        (requirement.ContextualSubstitutions is null || requirement.ContextualSubstitutions.Count <= 32 &&
            requirement.ContextualSubstitutions.All(p => Id(p.Key) && p.Value is not null &&
                Id(p.Value.ParentProcedureId) && ValidOption(p.Value.Replacement)));

    private static bool ValidOption(NativeCraftingRequirementOption? option) =>
        option is not null && Id(option.MechanicKey) && Id(option.SubjectId) &&
        Id(option.ParticipantRole) && option.MinimumRanks >= 0 &&
        Enum.IsDefined(option.Quantifier) && option.MinimumParticipants is >= 1 and <= 128 &&
        (option.MaximumParticipants is null ||
            (option.MaximumParticipants >= option.MinimumParticipants && option.MaximumParticipants <= 128)) &&
        (option.ContributionKey is null || Id(option.ContributionKey));

    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 200;
    private static bool ReferenceValid(NativeCraftingReference? value) =>
        value is not null && Id(value.DefinitionId) && Id(value.SourceId) && Id(value.Revision);
}
