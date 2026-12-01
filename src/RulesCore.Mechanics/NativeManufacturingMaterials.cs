namespace RulesCore.Mechanics;

/// <summary>Trusted material adapter. Facts are tied to actual occurrences;
/// catalog identity or a manually recorded harvest item is not provenance.
/// Qualification, applicability, transfer and explicit loss remain separate.</summary>
public sealed record NativeManufacturingMaterialAuthority(
    Func<NativeCraftingMaterialAllocation, NativeCraftingMaterialFacts?>? Facts = null,
    Func<NativeCraftingMaterialBinding, bool>? ValidateQuirkProjection = null,
    Func<NativeCraftingMaterialBinding, NativeCraftingProperty, NativeCraftingQuirkOccurrence?, bool?>? Applicable = null,
    Func<NativeCraftingMaterialBinding, NativeCraftingProperty, NativeCraftingProduct, bool?>? AuthorizeOrdinaryTransfer = null,
    Func<NativeCraftingProperty, NativeCraftingProduct, bool?>? DestinationEligible = null,
    Func<NativeCraftingMaterialBinding, NativeCraftingQuirkOccurrence, bool?>? QuirkApplicable = null,
    Func<NativeCraftingMaterialBinding, NativeCraftingQuirkOccurrence, NativeCraftingProduct, bool?>? AuthorizeQuirkTransfer = null,
    Func<NativeCraftingProduct, bool?>? HistoricalAllowancesValid = null,
    Func<NativeCraftingMaterialBinding, NativeCraftingProperty, bool?>? AuthorizeOrdinaryLoss = null,
    Func<NativeCraftingMaterialBinding, NativeCraftingQuirkOccurrence, bool?>? AuthorizeQuirkLoss = null);

/// <summary>Authored exact ordinary transfer. A null StageId selects the
/// immediate operation. Ambiguous source occurrences are never guessed.</summary>
public sealed record NativeManufacturingOrdinaryTransferRule(string MaterialRequirementId,
    string SourcePropertyId, NativeCraftingReference Definition, string OutputId,
    string DestinationPropertyId, string? StageId = null);

internal static class NativeManufacturingMaterials
{
    internal static bool ValidTransfers(NativeManufacturingOrdinaryTransferRule[] rules) =>
        rules.Length <= 128 && rules.All(r => r is not null &&
            NativeCraftingQuirks.Id(r.MaterialRequirementId) && NativeCraftingQuirks.Id(r.SourcePropertyId) &&
            NativeCraftingQuirks.ValidReference(r.Definition) && NativeCraftingQuirks.Id(r.OutputId) &&
            NativeCraftingQuirks.Id(r.DestinationPropertyId) &&
            (r.StageId is null || NativeCraftingQuirks.Id(r.StageId))) &&
        rules.Select(r => (r.StageId, r.OutputId, r.DestinationPropertyId)).Distinct().Count() == rules.Length;

    internal static bool ValidRuleTargets(IReadOnlyList<NativeCraftingMaterialRequirement> materials,
        IReadOnlyList<NativeCraftingRecipeProductDefinition> products,
        IReadOnlyList<NativeManufacturingOrdinaryTransferRule> ordinary,
        IReadOnlyList<NativeCraftingRecipeQuirkPropagationRule> quirks) =>
        ordinary.All(r => materials.Any(m => m.Id == r.MaterialRequirementId && !m.Reusable) &&
            products.Any(p => p.Id == r.OutputId && p.Quantity == 1 &&
                p.Properties?.Any(prop => prop.Id == r.DestinationPropertyId) != true)) &&
        quirks.All(r => materials.Any(m => m.Id == r.MaterialRequirementId && !m.Reusable) &&
            products.Any(p => p.Id == r.OutputId && p.Quantity == 1));

    internal static NativeCraftingMaterialPlan Plan(NativeCraftingScope scope,
        IReadOnlyList<NativeCraftingMaterialRequirement> requirements,
        IReadOnlyList<NativeCraftingMaterialAllocation> allocations,
        NativeManufacturingMaterialAuthority? authority) =>
        NativeCraftingRecipeMaterials.Plan(scope, requirements, allocations,
            authority?.Facts, authority?.ValidateQuirkProjection, authority?.Applicable);

    /// <summary>Whole-operation conservation of transferred ordinary and
    /// quirk effects. Every consumed property has exactly one explicit
    /// transfer or loss decision. No detached mirror or implicit extraction.
    /// The caller supplies the exact complete output set and returns the
    /// original material plan once through Foundation.</summary>
    internal static IReadOnlyList<NativeCraftingProduct>? Apply(NativeCraftingScope scope,
        NativeCraftingMaterialPlan plan, IReadOnlyDictionary<string, NativeCraftingProduct> outputs,
        IReadOnlyList<NativeManufacturingOrdinaryTransferRule> ordinary,
        IReadOnlyList<NativeCraftingRecipeQuirkPropagationRule> quirkRules,
        NativeManufacturingMaterialAuthority? authority,
        NativeManufacturingQuirkConfiguration? quirkConfiguration)
    {
        if (plan.Status != NativeCraftingPlanStatus.Resolved) return null;
        var source = plan.Materials.Where(m => !m.Reusable && m.Product is not null).ToArray();
        if (source.Any(m => !NativeCraftingQuirks.ValidProduct(m.Product!) ||
                m.Product!.Quirks.Count > 0 && authority?.ValidateQuirkProjection?.Invoke(m) != true ||
                (m.Product.Properties.Count != 0 || m.Product.Quirks.Count != 0) &&
                (m.Product.Quantity != 1 || m.Allocation.Quantity != 1 || plan.Materials.Count(x =>
                    x.Allocation.MaterialId == m.Allocation.MaterialId &&
                    x.Allocation.ProducerInvocationId == m.Allocation.ProducerInvocationId) != 1)))
            return null;
        if (source.Length == 0 && ordinary.Count == 0 && quirkRules.Count == 0)
            return outputs.Values.ToArray();

        var transfers = new List<NativeCraftingOrdinaryPropertyTransfer>();
        var movedOrdinary = new HashSet<(string Use, string Property)>();
        foreach (var rule in ordinary)
        {
            var matches = source.Where(m => m.Allocation.RequirementId == rule.MaterialRequirementId &&
                m.Product!.Properties.Any(p => p.PropertyId == rule.SourcePropertyId && p.Definition == rule.Definition &&
                    !m.Product.Quirks.Any(q => q.OccurrenceId == p.SourceOccurrenceId))).ToArray();
            if (matches.Length != 1 || !movedOrdinary.Add((matches[0].Allocation.UseId, rule.SourcePropertyId)))
                return null;
            transfers.Add(new(matches[0].Allocation.UseId, rule.SourcePropertyId, rule.OutputId, rule.DestinationPropertyId));
        }

        var selections = new List<NativeCraftingRecipeQuirkPropagationSelection>();
        var movedQuirks = new HashSet<(string Use, string Occurrence)>();
        foreach (var rule in quirkRules)
        {
            var matches = source.Where(m => m.Allocation.RequirementId == rule.MaterialRequirementId &&
                    m.Allocation.ProducerInvocationId is not null)
                .SelectMany(m => m.Product!.Quirks.Where(q => q.Definition == rule.Definition)
                    .Select(q => (Material: m, Quirk: q))).ToArray();
            if (matches.Length != 1 ||
                !movedQuirks.Add((matches[0].Material.Allocation.UseId, matches[0].Quirk.OccurrenceId))) return null;
            selections.Add(new(rule.Id, matches[0].Material.Allocation.UseId, matches[0].Quirk.OccurrenceId));
        }

        foreach (var material in source)
        {
            var product = material.Product!;
            var use = material.Allocation.UseId;
            foreach (var q in product.Quirks)
                if (!movedQuirks.Contains((use, q.OccurrenceId)) &&
                    authority?.AuthorizeQuirkLoss?.Invoke(material, q) != true) return null;
            foreach (var property in product.Properties.Where(p => !product.Quirks.Any(q => q.OccurrenceId == p.SourceOccurrenceId)))
                if (!movedOrdinary.Contains((use, property.PropertyId)) &&
                    authority?.AuthorizeOrdinaryLoss?.Invoke(material, property) != true) return null;
        }

        IReadOnlyDictionary<string, NativeCraftingProduct> result = outputs;
        if (transfers.Count != 0)
        {
            if (authority is null) return null;
            var projected = NativeCraftingDestinationEligibility.TransferOrdinaryProperties(plan, transfers, result,
                (m, p) => authority.Applicable?.Invoke(m, p, null),
                (m, p, output) => authority.AuthorizeOrdinaryTransfer?.Invoke(m, p, output),
                (p, output) => authority.DestinationEligible?.Invoke(p, output));
            if (projected is null) return null;
            result = projected;
        }
        if (selections.Count != 0)
        {
            if (authority is null || quirkConfiguration is null ||
                quirkConfiguration.Policy.ProcedureId != "manufacturing" ||
                quirkConfiguration.Policy.RequiresPotencyEvidence) return null;
            var projected = NativeCraftingDestinationEligibility.TransferQuirks(scope, plan,
                quirkRules, selections, result, quirkConfiguration.Policy, quirkConfiguration.Rules,
                (m, q) => authority.QuirkApplicable?.Invoke(m, q),
                (m, q, output) => authority.AuthorizeQuirkTransfer?.Invoke(m, q, output),
                output => authority.HistoricalAllowancesValid?.Invoke(output),
                quirkConfiguration.Eligible, quirkConfiguration.Excluded, quirkConfiguration.Conditions);
            if (projected.Status != NativeCraftingPlanStatus.Resolved) return null;
            result = projected.Products;
        }
        // Ordinary eligibility must still hold after intact quirk propagation.
        foreach (var transfer in transfers)
        {
            var target = result[transfer.OutputId];
            var property = target.Properties.SingleOrDefault(p => p.PropertyId == transfer.DestinationPropertyId);
            if (property is null || authority?.DestinationEligible?.Invoke(property, target with {
                    Properties = target.Properties.Where(p => p.PropertyId != property.PropertyId).ToArray()
                }) != true) return null;
        }
        // Prevent duplicate source occurrence/effect attribution across outputs
        // even when ordinary and Quirk transfers are combined.
        var outputProperties = result.Values.SelectMany(p => p.Properties.Where(prop =>
            !p.Quirks.Any(q => q.OccurrenceId == prop.SourceOccurrenceId))
            .Concat(p.Quirks.SelectMany(q => q.Properties))).ToArray();
        var outputQuirks = result.Values.SelectMany(p => p.Quirks).ToArray();
        if (outputProperties.Select(p => (p.SourceOccurrenceId, p.Definition)).Distinct().Count() != outputProperties.Length ||
            outputQuirks.Select(q => q.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != outputQuirks.Length)
            return null;
        return outputs.Keys.Select(id => result[id]).ToArray();
    }
}
