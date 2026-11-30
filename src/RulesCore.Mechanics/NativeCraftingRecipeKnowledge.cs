namespace RulesCore.Mechanics;

/// <summary>Independently verified knowledge occurrence. Source and revision
/// identify the learned definition, not a grant of access to its content.</summary>
public sealed record NativeCraftingRecipeKnowledgeEvidence(
    string CharacterId, long StateRevision, NativeCraftingReference Definition, string EvidenceId);

public sealed record NativeCraftingRecipeKnowledgeResult(
    bool? Known, string? EvidenceId, string? Issue);

public static class NativeCraftingRecipeKnowledge
{
    /// <summary>The host supplies a complete verified knowledge set for the
    /// specified character revision, or null if its coverage is unavailable.
    /// Never substitute a newer definition or infer knowledge from ranks.</summary>
    public static NativeCraftingRecipeKnowledgeResult Evaluate(
        NativeCraftingReference definition, string characterId, long stateRevision,
        IReadOnlyList<NativeCraftingRecipeKnowledgeEvidence>? knowledge)
    {
        if (!ValidReference(definition) || !ValidId(characterId) || stateRevision < 0 ||
            knowledge is null || knowledge.Count > 4096)
            return new(null, null, "recipe-knowledge-unresolved");
        var evidenceIds = new HashSet<string>(StringComparer.Ordinal);
        var definitions = new HashSet<NativeCraftingReference>();
        string? match = null;
        foreach (var entry in knowledge)
        {
            if (entry is null || entry.CharacterId != characterId ||
                entry.StateRevision != stateRevision || !ValidReference(entry.Definition) ||
                !ValidId(entry.EvidenceId) || !evidenceIds.Add(entry.EvidenceId) ||
                !definitions.Add(entry.Definition))
                return new(null, null, "invalid-recipe-knowledge-evidence");
            if (entry.Definition == definition)
                match = entry.EvidenceId;
        }
        return match is not null
            ? new(true, match, null)
            : new(false, null, "recipe-knowledge-missing");
    }

    /// <summary>Discover only a caller-provided candidate through the same exact
    /// source authority used for execution. A null result deliberately does not
    /// distinguish inaccessible content from missing content.</summary>
    public static NativeCraftingRecipe? Discover(INativeCraftingAuthority authority,
        NativeCraftingVerifiedContext context, NativeCraftingReference definition)
    {
        ArgumentNullException.ThrowIfNull(authority);
        ArgumentNullException.ThrowIfNull(context);
        if (!ValidReference(definition)) return null;
        var recipe = authority.GetRecipe(context, definition);
        return recipe?.Reference == definition && ValidId(recipe.ProcedureId) &&
            Enum.IsDefined(recipe.Kind) ? recipe : null;
    }

    /// <summary>Extend the existing learning eligibility gate with exact source
    /// resolution. The caller verifies the acquisition event and learner/trainer
    /// facts (including authored learning classification); this returns no grant.</summary>
    public static NativeRecipeLearningResult EvaluateLearning(INativeCraftingAuthority authority,
        NativeCraftingVerifiedContext context, NativeCraftingReference definition,
        NativeRecipeLearningRequest verifiedLearning)
    {
        ArgumentNullException.ThrowIfNull(verifiedLearning);
        if (!ValidReference(definition) || verifiedLearning.RecipeId != definition.DefinitionId ||
            Discover(authority, context, definition) is null)
            return new("unresolved", null, ["recipe-definition-unavailable"]);
        // Do not let a successful catalog lookup establish an acquisition entitlement.
        return NativeRecipeLearning.Evaluate(verifiedLearning);
    }

    private static bool ValidId(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 160;
    private static bool ValidReference(NativeCraftingReference? reference) =>
        reference is not null && ValidId(reference.DefinitionId) &&
        ValidId(reference.SourceId) && ValidId(reference.Revision);
}
