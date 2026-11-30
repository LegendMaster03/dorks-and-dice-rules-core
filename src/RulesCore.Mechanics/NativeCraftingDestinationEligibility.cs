namespace RulesCore.Mechanics;

/// <summary>
/// Additive destination eligibility boundary shared by compiled crafting
/// procedures. Source qualification, transfer permission, and destination
/// applicability are deliberately separate decisions. The caller supplies
/// independently verified procedure policy and contextual evidence, never
/// arbitrary transport callbacks or a new item/quirk representation.
/// </summary>
public static class NativeCraftingDestinationEligibility
{
    /// <summary>
    /// Transfer one explicitly selected ordinary property. This initial
    /// boundary supports singular consumed material and singular products only.
    /// The procedure must coordinate all outputs and invoke this once for a
    /// given source property; no multi-output conservation policy is inferred.
    /// </summary>
    public static NativeCraftingProduct? TransferOrdinaryProperty(
        NativeCraftingMaterialPlan plan, string useId, string sourcePropertyId,
        string destinationPropertyId, NativeCraftingProduct destination,
        Func<NativeCraftingMaterialBinding, NativeCraftingProperty, bool?> sourceApplicable,
        Func<NativeCraftingMaterialBinding, NativeCraftingProperty, NativeCraftingProduct, bool?> transferAuthorized,
        Func<NativeCraftingProperty, NativeCraftingProduct, bool?> destinationEligible)
    {
        if (plan.Status != NativeCraftingPlanStatus.Resolved ||
            !NativeCraftingQuirks.ValidProduct(destination) || destination.Quantity != 1)
            return null;
        var matching = plan.Materials.Where(m => m.Allocation.UseId == useId).ToArray();
        if (matching.Length != 1) return null;
        var material = matching[0];
        if (material.Reusable || material.Allocation.Quantity != 1 ||
            material.Product is not { Quantity: 1 } product ||
            !NativeCraftingQuirks.ValidProduct(product) || product.Definition != material.Definition ||
            plan.Materials.Count(m => m.Allocation.MaterialId == material.Allocation.MaterialId &&
                m.Allocation.ProducerInvocationId == material.Allocation.ProducerInvocationId) != 1)
            return null;
        var allocation = material.Allocation;
        var consumed = allocation.ProducerInvocationId is { } producer
            ? plan.IntermediateUses.Count(u => u.UseId == useId && u.InvocationId == producer &&
                u.ProductId == allocation.MaterialId && u.Quantity == 1) == 1
            : plan.Resources.Count(u => u.UseId == useId && u.HoldingId == allocation.MaterialId &&
                u.ConsumedQuantity == 1) == 1;
        if (!consumed) return null;

        // Recipe already distinguishes ordinary properties from quirk effects.
        var selected = NativeCraftingRecipeMaterials.SelectProperty(plan, useId,
            sourcePropertyId, destinationPropertyId);
        if (selected is null ||
            product.Properties.SingleOrDefault(p => p.PropertyId == sourcePropertyId) is not { } original ||
            sourceApplicable(material, original) != true ||
            transferAuthorized(material, original, destination) != true ||
            destinationEligible(selected, destination) != true ||
            destination.Properties.Concat(destination.Quirks.SelectMany(q => q.Properties))
                .Any(p => p.PropertyId == selected.PropertyId ||
                    (p.Definition == selected.Definition && p.SourceOccurrenceId == selected.SourceOccurrenceId)))
            return null;
        var result = destination with { Properties = [.. destination.Properties, selected] };
        return NativeCraftingQuirks.ValidProduct(result) ? result : null;
    }

    /// <summary>
    /// Reuse Recipe's singular intact propagation, then validate the entire
    /// output set with Quirk's exact projection, repeatability and scoped
    /// allowance rules. Transfer is not generation; no fallback or random
    /// reselection is allowed. The historical allowance decision is supplied
    /// by the owner of verified provenance (Q-01); unknown history fails closed.
    /// </summary>
    public static NativeCraftingRecipeQuirkPropagationResult TransferQuirks(
        NativeCraftingScope scope, NativeCraftingMaterialPlan plan,
        IReadOnlyList<NativeCraftingRecipeQuirkPropagationRule> transfers,
        IReadOnlyList<NativeCraftingRecipeQuirkPropagationSelection> selections,
        IReadOnlyDictionary<string, NativeCraftingProduct> outputs,
        NativeCraftingQuirkPolicy policy, IReadOnlyList<NativeCraftingQuirkRule> rules,
        Func<NativeCraftingMaterialBinding, NativeCraftingQuirkOccurrence, bool?> sourceApplicable,
        Func<NativeCraftingMaterialBinding, NativeCraftingQuirkOccurrence, NativeCraftingProduct, bool?> transferAuthorized,
        Func<NativeCraftingProduct, bool?> historicalAllowancesValid,
        IReadOnlySet<NativeCraftingReference>? recipeEligible = null,
        IReadOnlySet<NativeCraftingReference>? excluded = null,
        IReadOnlyDictionary<string, bool>? conditions = null,
        NativeCraftingPotencyResult? potency = null)
    {
        NativeCraftingRecipeQuirkPropagationResult Fail(string issue) =>
            new(NativeCraftingPlanStatus.Unresolved, new Dictionary<string, NativeCraftingProduct>(), issue);
        if (rules is null || rules.Count > 128 || rules.Any(r => !NativeCraftingQuirks.ValidRule(r)) ||
            rules.Select(r => r.Definition.Reference).Distinct().Count() != rules.Count ||
            policy is null || !NativeCraftingQuirks.Id(policy.Pool) ||
            (policy.RequiresPotencyEvidence && potency is null) ||
            (potency is not null && !NativeCraftingPotency.ValidResult(potency)))
            return Fail("destination-policy-unresolved");
        var byReference = rules.ToDictionary(r => r.Definition.Reference);

        bool ProjectionValid(NativeCraftingProduct p) =>
            NativeCraftingQuirks.ValidProduct(p) && p.Quirks.All(q =>
                byReference.TryGetValue(q.Definition, out var rule) &&
                NativeCraftingQuirks.OccurrenceMatchesRule(q, rule));

        bool Eligible(NativeCraftingQuirkOccurrence occurrence, NativeCraftingProduct destination)
        {
            if (!byReference.TryGetValue(occurrence.Definition, out var rule) ||
                !rule.Pools.Contains(policy.Pool, StringComparer.Ordinal) ||
                (recipeEligible is not null && !recipeEligible.Contains(rule.Definition.Reference)) ||
                excluded?.Contains(rule.Definition.Reference) == true ||
                (rule.MinimumPotency is int min && (potency is null || potency.Potency < min)) ||
                (rule.MaximumPotency is int max && (potency is null || potency.Potency > max)) ||
                rule.RequiredConditions?.Any(c =>
                    conditions?.Any(f => f.Key == c && f.Value) != true) == true)
                return false;

            // An incoming effect cannot serve as its own eligibility proof.
            var present = destination.Properties
                .Where(p => p.SourceOccurrenceId != occurrence.OccurrenceId)
                .Concat(destination.Quirks.Where(q => q.OccurrenceId != occurrence.OccurrenceId)
                    .SelectMany(q => q.Properties))
                .Select(p => p.Definition).ToHashSet();
            return (rule.RequiredProperties is null || rule.RequiredProperties.All(present.Contains)) &&
                (rule.ForbiddenProperties is null || !rule.ForbiddenProperties.Any(present.Contains));
        }

        // Eligibility is assessed against the original destination, not the
        // incidental iteration order of other selected source occurrences.
        if (outputs.Values.Any(p => !ProjectionValid(p)) ||
            outputs.Values.Select(p => p.ProductId).Distinct(StringComparer.Ordinal).Count() != outputs.Count)
            return Fail("destination-projection-unresolved");
        var originalById = outputs.Values.ToDictionary(p => p.ProductId, StringComparer.Ordinal);
        var result = NativeCraftingRecipeQuirkPropagation.Apply(plan, transfers, selections, outputs,
            ProjectionValid, (source, occurrence, target) =>
                sourceApplicable(source, occurrence) == true &&
                transferAuthorized(source, occurrence, originalById[target.ProductId]) == true &&
                Eligible(occurrence, originalById[target.ProductId]));
        if (result.Status != NativeCraftingPlanStatus.Resolved) return result;

        foreach (var (outputId, target) in result.Products)
        {
            var original = outputs[outputId];
            var incoming = target.Quirks.Where(q => !original.Quirks.Any(o => o.OccurrenceId == q.OccurrenceId)).ToArray();
            if (incoming.Any(q => !Eligible(q, target)) ||
                (incoming.Length != 0 && historicalAllowancesValid(target) != true))
                return Fail("destination-transfer-ineligible-or-history-unresolved");

            // Checkless validation retains original occurrence origins. It
            // validates exact projections and existing scoped allowances
            // without creating a new quirk or spending a new essence.
            var validation = NativeCraftingQuirks.Resolve(scope, target, NativeCraftingOutcomes.Checkless(),
                policy, rules, "destination-eligibility", "destination-unused-selection", "destination-unused-secondary",
                recipeEligible, excluded, conditions, potency: potency);
            if (validation.Status != NativeCraftingPlanStatus.Resolved || validation.Product is null)
                return Fail("destination-quirk-validation-unresolved:" + validation.Reason);
        }
        return result;
    }
}
