namespace RulesCore.Mechanics;

/// <summary>An explicit authored transfer from a material requirement to an
/// authored output ID. The exact quirk definition is not an occurrence ID.
/// The compiled procedure must independently support propagation.</summary>
public sealed record NativeCraftingRecipeQuirkPropagationRule(string Id,
    string MaterialRequirementId, NativeCraftingReference Definition, string OutputId);

/// <summary>Independently verified selection of one actual occurrence from a
/// resolved allocation; no effect, origin or property projection is supplied.</summary>
public sealed record NativeCraftingRecipeQuirkPropagationSelection(string RuleId,
    string UseId, string OccurrenceId);

public sealed record NativeCraftingRecipeQuirkPropagationResult(NativeCraftingPlanStatus Status,
    IReadOnlyDictionary<string, NativeCraftingProduct> Products, string? Issue = null);

/// <summary>Recipe-owned selection and accounting boundary. Quirk-owned
/// product, effect, transfer eligibility and limit checks are supplied by
/// compiled policy. No quirk is generated, renamed or implicitly propagated.
/// This helper operates on all outputs of one resolved operation, not a ledger.
/// </summary>
public static class NativeCraftingRecipeQuirkPropagation
{
    public static bool ValidateRules(IReadOnlyList<NativeCraftingRecipeQuirkPropagationRule>? rules)
    {
        if (rules is null || rules.Count > 128) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        return rules.All(r => r is not null && Id(r.Id) && ids.Add(r.Id) &&
            Id(r.MaterialRequirementId) && ReferenceValid(r.Definition) && Id(r.OutputId));
    }

    /// <summary>Transfer intact occurrences from fully consumed, singular
    /// intermediates into singular outputs. Batch splitting, copying, reusable
    /// equipment and changing occurrence/effect identities are unsupported.
    /// The caller supplies the complete output set keyed by authored output ID,
    /// records the material plan once through Foundation, and invokes the Quirk
    /// owner's applicable policy before returning resolved consequences.</summary>
    public static NativeCraftingRecipeQuirkPropagationResult Apply(
        NativeCraftingMaterialPlan plan,
        IReadOnlyList<NativeCraftingRecipeQuirkPropagationRule> rules,
        IReadOnlyList<NativeCraftingRecipeQuirkPropagationSelection> selections,
        IReadOnlyDictionary<string, NativeCraftingProduct> outputs,
        Func<NativeCraftingProduct, bool> validateQuirkProduct,
        Func<NativeCraftingMaterialBinding, NativeCraftingQuirkOccurrence, NativeCraftingProduct, bool> authorizeTransfer)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(selections);
        ArgumentNullException.ThrowIfNull(outputs);
        ArgumentNullException.ThrowIfNull(validateQuirkProduct);
        ArgumentNullException.ThrowIfNull(authorizeTransfer);
        NativeCraftingRecipeQuirkPropagationResult Fail(string issue) =>
            new(NativeCraftingPlanStatus.Unresolved,
                new Dictionary<string, NativeCraftingProduct>(), issue);
        if (plan.Status != NativeCraftingPlanStatus.Resolved || !ValidateRules(rules) ||
            selections.Count != rules.Count || outputs.Count > 128 ||
            outputs.Any(p => !Id(p.Key) || !validateQuirkProduct(p.Value)) ||
            outputs.Values.Select(p => p.ProductId).Distinct(StringComparer.Ordinal).Count() != outputs.Count)
            return Fail("invalid-quirk-propagation");
        // The targets must not already contain source occurrences or detached
        // source effect copies, even when no propagation rule was requested.
        var sourceQuirks = plan.Materials.Where(m => m.Product is not null)
            .SelectMany(m => m.Product!.Quirks).ToArray();
        var sourceOccurrenceIds = sourceQuirks.Select(q => q.OccurrenceId).ToHashSet(StringComparer.Ordinal);
        var sourceEffectIds = sourceQuirks.SelectMany(q => q.Properties).Select(p => p.PropertyId)
            .ToHashSet(StringComparer.Ordinal);
        if (outputs.Values.Any(p => p.Quirks.Any(q => sourceOccurrenceIds.Contains(q.OccurrenceId)) ||
            p.Properties.Any(prop => sourceOccurrenceIds.Contains(prop.SourceOccurrenceId) ||
                sourceEffectIds.Contains(prop.PropertyId))))
            return Fail("unrequested-source-quirk-projection");
        var usedRules = new HashSet<string>(StringComparer.Ordinal);
        var usedOccurrences = new HashSet<string>(StringComparer.Ordinal);
        foreach (var q in outputs.Values.SelectMany(p => p.Quirks))
            if (!usedOccurrences.Add(q.OccurrenceId)) return Fail("duplicate-output-quirk-occurrence");
        var resolved = outputs.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        var byRule = rules.ToDictionary(r => r.Id, StringComparer.Ordinal);
        foreach (var selection in selections)
        {
            if (selection is null || !Id(selection.RuleId) || !Id(selection.UseId) ||
                !Id(selection.OccurrenceId) || !usedRules.Add(selection.RuleId) ||
                !byRule.TryGetValue(selection.RuleId, out var rule) ||
                !resolved.TryGetValue(rule.OutputId, out var target) || target.Quantity != 1)
                return Fail("invalid-quirk-propagation-selection");
            var sources = plan.Materials.Where(m => m.Allocation.UseId == selection.UseId).ToArray();
            if (sources.Length != 1) return Fail("quirk-propagation-source-unavailable");
            var source = sources[0];
            var allocation = source.Allocation;
            if (source.Reusable || allocation.ProducerInvocationId is not { } producer ||
                allocation.RequirementId != rule.MaterialRequirementId ||
                allocation.Quantity != 1 || allocation.RetainedQuantity != 0 ||
                source.Product is not { Quantity: 1 } product ||
                product.ProductId != allocation.MaterialId || product.Definition != source.Definition ||
                !validateQuirkProduct(product) ||
                plan.IntermediateUses.Count(u => u.UseId == allocation.UseId &&
                    u.InvocationId == producer && u.ProductId == allocation.MaterialId &&
                    u.Quantity == 1) != 1 ||
                plan.Materials.Count(m => m.Allocation.ProducerInvocationId == producer &&
                    m.Allocation.MaterialId == allocation.MaterialId) != 1)
                return Fail("quirk-propagation-requires-consumed-singular-intermediate");
            var matching = product.Quirks.Where(q => q.OccurrenceId == selection.OccurrenceId &&
                q.Definition == rule.Definition).ToArray();
            if (matching.Length != 1 || !usedOccurrences.Add(selection.OccurrenceId))
                return Fail("quirk-propagation-occurrence-unavailable-or-duplicated");
            var quirk = matching[0];
            if (!authorizeTransfer(source, quirk, target)) return Fail("quirk-propagation-not-authorized");

            // Preserve the exact occurrence and only its existing top-level
            // mirrors. No unrelated material property or quirk is copied.
            // Quirk validation is authoritative for exact mirrors and effects.
            var mirrors = product.Properties.Where(p => p.SourceOccurrenceId == quirk.OccurrenceId).ToArray();
            var proposed = target with {
                Quirks = [.. target.Quirks, quirk],
                Properties = [.. target.Properties, .. mirrors]
            };
            var withReceipt = NativeCraftingProvenance.TransferOccurrence(product, quirk, proposed);
            if (withReceipt is null || !validateQuirkProduct(withReceipt))
                return Fail("quirk-propagation-product-unresolved");
            resolved[rule.OutputId] = withReceipt;
        }
        return new(NativeCraftingPlanStatus.Resolved, resolved);
    }

    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 200;
    private static bool ReferenceValid(NativeCraftingReference? value) =>
        value is not null && Id(value.DefinitionId) && Id(value.SourceId) && Id(value.Revision);
}
