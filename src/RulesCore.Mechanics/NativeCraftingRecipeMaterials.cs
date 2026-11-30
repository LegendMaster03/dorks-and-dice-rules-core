namespace RulesCore.Mechanics;

/// <summary>All authored selector dimensions are conjunctive; members of one
/// dimension are alternatives (all required properties must match). At least
/// one nonempty supported restriction is required. Provenance means verified material provenance, not catalog source.</summary>
public sealed record NativeCraftingMaterialSelector(
    IReadOnlyList<NativeCraftingReference>? Definitions = null,
    IReadOnlyList<string>? Categories = null,
    IReadOnlyList<string>? SourceIds = null,
    IReadOnlyList<string>? ProvenanceIds = null,
    IReadOnlyList<NativeCraftingReference>? RequiredProperties = null);

public sealed record NativeCraftingMaterialRequirement(
    string Id, long Quantity, NativeCraftingMaterialSelector Default,
    long RetainedQuantity = 0, bool Reusable = false,
    IReadOnlyDictionary<string, NativeCraftingMaterialSelector>? Alternatives = null);

/// <summary>Selection is independently authorized by the procedure/host.
/// A null ProducerInvocationId addresses a verified external holding; otherwise
/// MaterialId addresses the exact producer-pinned internal product.</summary>
public sealed record NativeCraftingMaterialAllocation(
    string RequirementId, string UseId, string MaterialId, long Quantity,
    long RetainedQuantity = 0, string OptionId = "default",
    string? ProducerInvocationId = null);

/// <summary>Optional read-only material facts supplied by a trusted catalog or
/// inventory adapter, bound to the exact verified location and definition.
/// No quantity or separate inventory is represented here.</summary>
public sealed record NativeCraftingMaterialFacts(
    string MaterialId, string? ProducerInvocationId, NativeCraftingReference Definition,
    string EvidenceId, IReadOnlyList<string>? Categories = null,
    IReadOnlyList<string>? ProvenanceIds = null,
    IReadOnlyList<NativeCraftingReference>? Properties = null);

public sealed record NativeCraftingMaterialBinding(
    NativeCraftingMaterialAllocation Allocation, NativeCraftingReference Definition,
    bool Reusable, NativeCraftingProduct? Product, string? FactsEvidenceId);

public sealed record NativeCraftingMaterialPlan(
    NativeCraftingPlanStatus Status, IReadOnlyList<NativeCraftingResourceUse> Resources,
    IReadOnlyList<NativeCraftingIntermediateUse> IntermediateUses,
    IReadOnlyList<NativeCraftingMaterialBinding> Materials, string? Issue = null);

/// <summary>Plans material selections against the current Foundation scope.
/// The result is not a reservation, transaction, or authorization. Only a
/// procedure's resolved root/child step or RecordExpenditures records uses.</summary>
public static class NativeCraftingRecipeMaterials
{
    public static NativeCraftingMaterialPlan Plan(
        NativeCraftingScope scope, IReadOnlyList<NativeCraftingMaterialRequirement> requirements,
        IReadOnlyList<NativeCraftingMaterialAllocation> allocations,
        Func<NativeCraftingMaterialAllocation, NativeCraftingMaterialFacts?>? verifiedFacts = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(requirements);
        ArgumentNullException.ThrowIfNull(allocations);
        NativeCraftingMaterialPlan Fail(string issue, bool denied = false) =>
            new(denied ? NativeCraftingPlanStatus.Ineligible : NativeCraftingPlanStatus.Unresolved,
                [], [], [], issue);
        if (requirements.Count > 128 || allocations.Count > 128)
            return Fail("recipe-material-limit");

        if (!ValidateRequirements(requirements))
            return Fail("invalid-recipe-material-requirement");
        var byId = requirements.ToDictionary(r => r.Id, StringComparer.Ordinal);

        var uses = new HashSet<string>(StringComparer.Ordinal);
        var balance = new Dictionary<(string? Producer, string Material), long>();
        var requiredRemaining = requirements.ToDictionary(r => r.Id, r => r.Quantity, StringComparer.Ordinal);
        var retainedRemaining = requirements.ToDictionary(r => r.Id, r => r.RetainedQuantity, StringComparer.Ordinal);
        var choices = new Dictionary<string, string>(StringComparer.Ordinal);
        var resources = new List<NativeCraftingResourceUse>();
        var intermediates = new List<NativeCraftingIntermediateUse>();
        var bindings = new List<NativeCraftingMaterialBinding>();
        foreach (var allocation in allocations)
        {
            if (allocation is null || !Id(allocation.RequirementId) || !Id(allocation.UseId) ||
                !Id(allocation.MaterialId) || !Id(allocation.OptionId) ||
                (allocation.ProducerInvocationId is not null && !Id(allocation.ProducerInvocationId)) ||
                allocation.Quantity <= 0 || allocation.RetainedQuantity < 0 ||
                allocation.RetainedQuantity > allocation.Quantity ||
                !uses.Add(allocation.UseId) ||
                !byId.TryGetValue(allocation.RequirementId, out var req))
                return Fail("invalid-recipe-material-allocation");
            if (choices.TryGetValue(req.Id, out var prior) && prior != allocation.OptionId)
                return Fail("mixed-material-alternatives");
            choices[req.Id] = allocation.OptionId;

            NativeCraftingMaterialSelector selector;
            if (allocation.OptionId == "default") selector = req.Default;
            else if (req.Alternatives?.TryGetValue(allocation.OptionId, out var alternative) == true)
                selector = alternative;
            else return Fail("material-substitution-not-permitted");

            if (requiredRemaining[req.Id] < allocation.Quantity ||
                retainedRemaining[req.Id] < allocation.RetainedQuantity)
                return Fail("material-allocation-exceeds-requirement");
            requiredRemaining[req.Id] -= allocation.Quantity;
            retainedRemaining[req.Id] -= allocation.RetainedQuantity;

            NativeCraftingReference definition;
            NativeCraftingProduct? product = null;
            long? available;
            if (allocation.ProducerInvocationId is { } producer)
            {
                var stock = scope.Intermediates.FirstOrDefault(i =>
                    i.InvocationId == producer && i.Product.ProductId == allocation.MaterialId);
                if (stock is null) return Fail("intermediate-material-unavailable");
                definition = stock.Product.Definition;
                product = stock.Product;
                available = product.Quantity;
            }
            else
            {
                if (!scope.Context.Holdings.TryGetValue(allocation.MaterialId, out var holding))
                    return Fail("material-holding-unavailable");
                definition = holding.Definition;
                available = scope.RemainingHoldingQuantity(allocation.MaterialId);
                product = scope.Context.ExistingItems.FirstOrDefault(i =>
                    i.HoldingId == allocation.MaterialId)?.Product;
                if (product is not null && product.Definition != definition)
                    return Fail("material-item-definition-mismatch");
            }

            if (available is null || !ReferenceValid(definition))
                return Fail("material-holding-unresolved");
            var key = (allocation.ProducerInvocationId, allocation.MaterialId);
            var remaining = balance.GetValueOrDefault(key, available.Value);
            if (remaining < allocation.Quantity)
                return Fail("insufficient-selected-material", true);
            balance[key] = remaining - allocation.Quantity;

            if (selector.Definitions is { Count: > 0 } defs && !defs.Contains(definition) ||
                selector.SourceIds is { Count: > 0 } sources &&
                    !sources.Contains(definition.SourceId, StringComparer.Ordinal))
                return Fail("material-definition-or-source-mismatch", true);

            NativeCraftingMaterialFacts? facts = null;
            var needsFacts = selector.Categories is { Count: > 0 } ||
                selector.ProvenanceIds is { Count: > 0 } ||
                (selector.RequiredProperties is { Count: > 0 } && product is null);
            if (needsFacts)
            {
                facts = verifiedFacts?.Invoke(allocation);
                if (facts is null || facts.MaterialId != allocation.MaterialId ||
                    facts.ProducerInvocationId != allocation.ProducerInvocationId ||
                    facts.Definition != definition || !Id(facts.EvidenceId) ||
                    !ValidIds(facts.Categories) || !ValidIds(facts.ProvenanceIds) ||
                    !ValidReferences(facts.Properties))
                    return Fail("material-facts-unresolved");
            }
            if (selector.Categories is { Count: > 0 } categories)
            {
                if (facts?.Categories is null) return Fail("material-category-unresolved");
                if (!categories.Any(c => facts.Categories.Contains(c, StringComparer.Ordinal)))
                    return Fail("material-category-mismatch", true);
            }
            if (selector.ProvenanceIds is { Count: > 0 } provenance)
            {
                if (facts?.ProvenanceIds is null) return Fail("material-provenance-unresolved");
                if (!provenance.Any(p => facts.ProvenanceIds.Contains(p, StringComparer.Ordinal)))
                    return Fail("material-provenance-mismatch", true);
            }
            if (selector.RequiredProperties is { Count: > 0 } properties)
            {
                var actual = product is null ? facts?.Properties :
                    product.Properties.Select(p => p.Definition).ToArray();
                if (actual is null) return Fail("material-properties-unresolved");
                if (!properties.All(actual.Contains)) return Fail("material-properties-mismatch", true);
            }

            bindings.Add(new(allocation, definition, req.Reusable, product, facts?.EvidenceId));
            if (!req.Reusable)
            {
                if (allocation.ProducerInvocationId is { } invocation)
                    intermediates.Add(new(allocation.UseId, invocation, allocation.MaterialId,
                        allocation.Quantity));
                else resources.Add(new(allocation.UseId, allocation.MaterialId,
                    allocation.Quantity, allocation.RetainedQuantity));
            }
        }
        if (requiredRemaining.Values.Any(v => v != 0) || retainedRemaining.Values.Any(v => v != 0))
            return Fail("incomplete-recipe-material-selection");
        return new(NativeCraftingPlanStatus.Resolved, resources.ToArray(),
            intermediates.ToArray(), bindings.ToArray());
    }

    // No quirk or property propagates automatically. A procedure may explicitly
    // derive a property from one selected source projection, preserving its
    // exact source occurrence and value. Property semantics remain external.
    public static NativeCraftingProperty? SelectProperty(NativeCraftingMaterialPlan plan,
        string useId, string sourcePropertyId, string resultPropertyId)
    {
        if (plan.Status != NativeCraftingPlanStatus.Resolved ||
            !Id(useId) || !Id(sourcePropertyId) || !Id(resultPropertyId))
            return null;
        var source = plan.Materials.SingleOrDefault(m => m.Allocation.UseId == useId);
        var property = source?.Product?.Properties.SingleOrDefault(p => p.PropertyId == sourcePropertyId);
        // Source attribution and effect IDs both identify a quirk-derived
        // projection. Never relabel it as an independent ordinary property.
        if (property is null || source?.Product is not { } product ||
            product.Quirks.Any(q => q.OccurrenceId == property.SourceOccurrenceId ||
                q.Properties.Any(p => p.PropertyId == property.PropertyId)))
            return null;
        return property with {
            PropertyId = resultPropertyId, Value = property.Value?.Clone()
        };
    }

    /// <summary>Structural validation shared by authored parameter codecs and
    /// runtime allocation. This does not establish actual item availability.</summary>
    public static bool ValidateRequirements(IReadOnlyList<NativeCraftingMaterialRequirement> requirements)
    {
        if (requirements is null || requirements.Count > 128) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        return requirements.All(req => req is not null && Id(req.Id) && ids.Add(req.Id) &&
            req.Quantity > 0 && req.RetainedQuantity >= 0 && req.RetainedQuantity <= req.Quantity &&
            (!req.Reusable || req.RetainedQuantity == 0) && ValidSelector(req.Default) &&
            (req.Alternatives is null || req.Alternatives.Count <= 128 &&
                req.Alternatives.All(p => Id(p.Key) && p.Key != "default" && ValidSelector(p.Value))));
    }

    private static bool ValidSelector(NativeCraftingMaterialSelector? selector) =>
        selector is not null &&
        (selector.Definitions is { Count: > 0 } || selector.Categories is { Count: > 0 } ||
            selector.SourceIds is { Count: > 0 } || selector.ProvenanceIds is { Count: > 0 } ||
            selector.RequiredProperties is { Count: > 0 }) &&
        ValidReferences(selector.Definitions) && ValidIds(selector.Categories) &&
        ValidIds(selector.SourceIds) && ValidIds(selector.ProvenanceIds) &&
        ValidReferences(selector.RequiredProperties) &&
        selector.Definitions?.Count != 0 && selector.Categories?.Count != 0 &&
        selector.SourceIds?.Count != 0 && selector.ProvenanceIds?.Count != 0 &&
        selector.RequiredProperties?.Count != 0;
    private static bool ValidReferences(IReadOnlyList<NativeCraftingReference>? values) =>
        values is null || values.Count <= 128 && values.All(ReferenceValid) &&
            values.Distinct().Count() == values.Count;
    private static bool ValidIds(IReadOnlyList<string>? values) =>
        values is null || values.Count <= 128 && values.All(Id) &&
            values.Distinct(StringComparer.Ordinal).Count() == values.Count;
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 200;
    private static bool ReferenceValid(NativeCraftingReference? value) =>
        value is not null && Id(value.DefinitionId) && Id(value.SourceId) && Id(value.Revision);
}
