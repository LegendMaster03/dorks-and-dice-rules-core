namespace RulesCore.Mechanics;

public sealed record NativeCraftingRelicPlan(
    NativeCraftingPlanStatus Status, bool? Assembled,
    NativeCraftingMaterialPlan? Materials, IReadOnlyList<string> Reasons);

/// <summary>Composes existing relic adjudication with verified Foundation
/// material allocation. The compiled procedure selects the authored fragment
/// identities (including magical classification) and verifies attempt history
/// and check evidence. This helper neither persists history nor spends materials.</summary>
public static class NativeCraftingRecipeRelic
{
    public static NativeCraftingRelicPlan Resolve(NativeCraftingScope scope,
        NativeRelicAssemblyRequest verifiedAttempt,
        IReadOnlyList<NativeCraftingReference> authoredMatchingFragmentDefinitions,
        IReadOnlyList<NativeCraftingMaterialAllocation> allocations,
        Func<NativeCraftingMaterialAllocation, NativeCraftingMaterialFacts?> verifiedFacts)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(verifiedAttempt);
        ArgumentNullException.ThrowIfNull(verifiedFacts);
        var request = verifiedAttempt.Reconstruction;
        if (request is null || request.RequiredFragments is < 1 or > 1_000_000 ||
            string.IsNullOrWhiteSpace(request.OriginId) || request.OriginId.Length > 160 ||
            authoredMatchingFragmentDefinitions is not { Count: > 0 })
            return new(NativeCraftingPlanStatus.Unresolved, null, null, ["invalid-relic-material-requirement"]);

        // Catalog source and historical provenance are distinct. No fragment
        // quantity or provenance is accepted from the old aggregate request.
        var materials = NativeCraftingRecipeMaterials.Plan(scope,
            [new("fragments", request.RequiredFragments,
                new(Definitions: authoredMatchingFragmentDefinitions, ProvenanceIds: [request.OriginId]))],
            allocations, verifiedFacts);
        if (materials.Status != NativeCraftingPlanStatus.Resolved)
            return new(materials.Status, null, null, [materials.Issue ?? "relic-materials-unresolved"]);

        var verifiedFragments = materials.Materials.Select(m =>
            new NativeRelicFragment(request.OriginId, request.MagicalResult,
                checked((int)m.Allocation.Quantity))).ToArray();
        var result = NativeRelicAssembly.Resolve(verifiedAttempt with {
            Reconstruction = request with { AvailableFragments = verifiedFragments }
        });
        if (result.Status != "resolved" || result.Assembled is null)
            return new(result.Status == "ineligible" ? NativeCraftingPlanStatus.Ineligible :
                NativeCraftingPlanStatus.Unresolved, null, null, result.Reasons);

        // The caller decides whether a resolved failure consumes any of the
        // proposed allocation. A material plan is not a committed consequence.
        return new(NativeCraftingPlanStatus.Resolved, result.Assembled, materials, result.Reasons);
    }
}
