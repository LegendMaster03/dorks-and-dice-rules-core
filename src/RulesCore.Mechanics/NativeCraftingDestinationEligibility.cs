namespace RulesCore.Mechanics;

/// <summary>Exact selection of an ordinary property from a material allocation
/// into one authored output. It is not a source qualification or entitlement.</summary>
public sealed record NativeCraftingOrdinaryPropertyTransfer(string UseId, string SourcePropertyId,
    string OutputId, string DestinationPropertyId);

public sealed record NativeCraftingOrdinaryPropertyDerivation(string UseId, string SourcePropertyId,
    string OutputId, string DestinationPropertyId, NativeCraftingReference Definition);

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
    /// Apply explicit ordinary property transfers to the complete output set.
    /// Each source occurrence/definition may transfer at most once; no split,
    /// batch copying, or extraction from reusable equipment is inferred.
    /// </summary>
    public static IReadOnlyDictionary<string, NativeCraftingProduct>? TransferOrdinaryProperties(
        NativeCraftingMaterialPlan plan,
        IReadOnlyList<NativeCraftingOrdinaryPropertyTransfer> transfers,
        IReadOnlyDictionary<string, NativeCraftingProduct> outputs,
        Func<NativeCraftingMaterialBinding, NativeCraftingProperty, bool?> sourceApplicable,
        Func<NativeCraftingMaterialBinding, NativeCraftingProperty, NativeCraftingProduct, bool?> transferAuthorized,
        Func<NativeCraftingProperty, NativeCraftingProduct, bool?> destinationEligible)
    {
        if (plan.Status != NativeCraftingPlanStatus.Resolved || transfers.Count > 128 || outputs.Count > 128 ||
            outputs.Any(p => !NativeCraftingQuirks.Id(p.Key) || !NativeCraftingQuirks.ValidProduct(p.Value)) ||
            outputs.Values.Select(p => p.ProductId).Distinct(StringComparer.Ordinal).Count() != outputs.Count)
            return null;
        var result = outputs.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        var used = new HashSet<(string, NativeCraftingReference)>();
        var added = new List<(string OutputId, NativeCraftingProperty Property)>();
        foreach (var transfer in transfers)
        {
            if (transfer is null || !NativeCraftingQuirks.Id(transfer.UseId) ||
                !NativeCraftingQuirks.Id(transfer.SourcePropertyId) ||
                !NativeCraftingQuirks.Id(transfer.DestinationPropertyId) ||
                !NativeCraftingQuirks.Id(transfer.OutputId) ||
                !outputs.TryGetValue(transfer.OutputId, out var original)) return null;
            var projected = TransferOrdinaryProperty(plan, transfer.UseId, transfer.SourcePropertyId,
                transfer.DestinationPropertyId, original, sourceApplicable, transferAuthorized, destinationEligible);
            if (projected is null) return null;
            var property = projected.Properties.Last();
            if (!used.Add((property.SourceOccurrenceId, property.Definition)) ||
                outputs.Values.SelectMany(p => p.Properties.Concat(p.Quirks.SelectMany(q => q.Properties)))
                    .Any(p => p.SourceOccurrenceId == property.SourceOccurrenceId &&
                        p.Definition == property.Definition)) return null;
            var current = result[transfer.OutputId];
            var next = current with { Properties = [.. current.Properties, property] };
            if (!NativeCraftingQuirks.ValidProduct(next)) return null;
            result[transfer.OutputId] = next;
            added.Add((transfer.OutputId, property));
        }

        // Do not let an incidentally later transfer invalidate an earlier
        // eligibility decision. The incoming property itself is not evidence.
        foreach (var (outputId, property) in added)
        {
            var target = result[outputId];
            var beforeProperty = target with {
                Properties = target.Properties.Where(p => p.PropertyId != property.PropertyId).ToArray()
            };
            if (destinationEligible(property, beforeProperty) != true) return null;
        }
        return result;
    }

    private static NativeCraftingProduct? TransferOrdinaryProperty(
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
        if (allocation.RetainedQuantity is < 0 or > 1 ||
            !NativeCraftingProvenance.Valid(product) || !NativeCraftingProvenance.Valid(destination))
            return null;
        // Retained composition is consumed inventory. Match the exact debit;
        // intermediate uses have no retained-quantity representation.
        var consumed = allocation.ProducerInvocationId is { } producer
            ? allocation.RetainedQuantity == 0 && product.ProductId == allocation.MaterialId &&
                plan.IntermediateUses.Count(u => u.UseId == useId && u.InvocationId == producer &&
                    u.ProductId == allocation.MaterialId && u.Quantity == 1) == 1
            : plan.Resources.Count(u => u.UseId == useId && u.HoldingId == allocation.MaterialId &&
                u.ConsumedQuantity == 1 && u.RetainedQuantity == allocation.RetainedQuantity) == 1;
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
    /// Derive an ordinary batch attribute from an explicitly authorized
    /// consumed material allocation. This is not transfer of a unique
    /// occurrence. The authorization must establish that this exact property
    /// and consumed quantity may derive an attribute on the destination batch.
    /// No detached effect, implied copying, or quirk/allowance transfer occurs.
    /// </summary>
    public static IReadOnlyDictionary<string, NativeCraftingProduct>? DeriveOrdinaryProperties(
        NativeCraftingMaterialPlan plan,
        IReadOnlyList<NativeCraftingOrdinaryPropertyDerivation> derivations,
        IReadOnlyDictionary<string, NativeCraftingProduct> outputs,
        Func<NativeCraftingMaterialBinding, NativeCraftingProperty, bool?> sourceApplicable,
        Func<NativeCraftingMaterialBinding, NativeCraftingProperty, NativeCraftingProduct, bool?> derivationAuthorized,
        Func<NativeCraftingProperty, NativeCraftingProduct, bool?> destinationEligible)
    {
        if (plan.Status != NativeCraftingPlanStatus.Resolved || derivations.Count > 128 ||
            outputs.Count > 128 ||
            outputs.Any(p => !NativeCraftingQuirks.Id(p.Key) || !NativeCraftingQuirks.ValidProduct(p.Value)) ||
            outputs.Values.Select(p => p.ProductId).Distinct(StringComparer.Ordinal).Count() != outputs.Count)
            return null;
        var result = outputs.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        var used = new HashSet<(string, NativeCraftingReference)>();
        var added = new List<(string OutputId, NativeCraftingProperty Property)>();
        foreach (var derivation in derivations)
        {
            if (derivation is null || !NativeCraftingQuirks.Id(derivation.UseId) ||
                !NativeCraftingQuirks.Id(derivation.SourcePropertyId) ||
                !NativeCraftingQuirks.Id(derivation.DestinationPropertyId) ||
                !NativeCraftingQuirks.Id(derivation.OutputId) ||
                !NativeCraftingQuirks.ValidReference(derivation.Definition) ||
                !outputs.TryGetValue(derivation.OutputId, out var original))
                return null;
            var matching = plan.Materials.Where(m => m.Allocation.UseId == derivation.UseId).ToArray();
            if (matching.Length != 1) return null;
            var source = matching[0];
            var allocation = source.Allocation;
            if (source.Reusable || allocation.Quantity <= 0 || allocation.RetainedQuantity < 0 ||
                allocation.RetainedQuantity >= allocation.Quantity ||
                source.Product is not { } product || product.Quantity < allocation.Quantity ||
                product.Definition != source.Definition || !NativeCraftingQuirks.ValidProduct(product) ||
                !NativeCraftingProvenance.Valid(product) || !NativeCraftingProvenance.Valid(original))
                return null;
            var consumed = allocation.ProducerInvocationId is { } producer
                ? allocation.RetainedQuantity == 0 && product.ProductId == allocation.MaterialId &&
                    plan.IntermediateUses.Count(u =>
                    u.UseId == allocation.UseId && u.InvocationId == producer &&
                    u.ProductId == allocation.MaterialId && u.Quantity == allocation.Quantity) == 1
                : plan.Resources.Count(u => u.UseId == allocation.UseId &&
                    u.HoldingId == allocation.MaterialId && u.ConsumedQuantity == allocation.Quantity &&
                    u.RetainedQuantity == allocation.RetainedQuantity) == 1;
            if (!consumed) return null;
            var selected = NativeCraftingRecipeMaterials.SelectProperty(plan, allocation.UseId,
                derivation.SourcePropertyId, derivation.DestinationPropertyId);
            if (selected is null || selected.Definition != derivation.Definition ||
                product.Properties.SingleOrDefault(p => p.PropertyId == derivation.SourcePropertyId) is not { } sourceProperty ||
                sourceApplicable(source, sourceProperty) != true ||
                derivationAuthorized(source, sourceProperty, original) != true ||
                !used.Add((selected.SourceOccurrenceId, selected.Definition)) ||
                outputs.Values.SelectMany(p => p.Properties.Concat(p.Quirks.SelectMany(q => q.Properties)))
                    .Any(p => p.SourceOccurrenceId == selected.SourceOccurrenceId && p.Definition == selected.Definition))
                return null;
            var current = result[derivation.OutputId];
            var next = current with { Properties = [.. current.Properties, selected] };
            if (!NativeCraftingQuirks.ValidProduct(next)) return null;
            result[derivation.OutputId] = next;
            added.Add((derivation.OutputId, selected));
        }
        foreach (var (outputId, property) in added)
        {
            var target = result[outputId];
            if (destinationEligible(property, target with {
                Properties = target.Properties.Where(p => p.PropertyId != property.PropertyId).ToArray()
            }) != true) return null;
        }
        return result;
    }

    // Shared property-dependent quirk eligibility. The occurrence itself
    // (including its exact mirrored properties) is never its own evidence.
    internal static bool QuirkPropertiesEligible(NativeCraftingQuirkRule rule,
        NativeCraftingQuirkOccurrence occurrence, NativeCraftingProduct destination)
    {
        var present = destination.Properties
            .Where(p => p.SourceOccurrenceId != occurrence.OccurrenceId)
            .Concat(destination.Quirks.Where(q => q.OccurrenceId != occurrence.OccurrenceId)
                .SelectMany(q => q.Properties)).Select(p => p.Definition).ToHashSet();
        return (rule.RequiredProperties is null || rule.RequiredProperties.All(present.Contains)) &&
            (rule.ForbiddenProperties is null || !rule.ForbiddenProperties.Any(present.Contains));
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

            return QuirkPropertiesEligible(rule, occurrence, destination);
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
            var validation = NativeCraftingQuirks.ValidateExisting(scope, target, policy, rules,
                recipeEligible, excluded, conditions, potency);
            if (validation.Status != NativeCraftingPlanStatus.Resolved || validation.Product is null)
                return Fail("destination-quirk-validation-unresolved:" + validation.Reason);
        }
        return result;
    }
}
