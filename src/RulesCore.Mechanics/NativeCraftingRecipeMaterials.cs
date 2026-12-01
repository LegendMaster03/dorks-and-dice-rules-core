using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>All authored selector dimensions are conjunctive; members of one
/// dimension are alternatives (all required properties must match). At least
/// one nonempty supported restriction is required. Provenance means verified material provenance, not catalog source.</summary>
public sealed record NativeCraftingMaterialSelector(
    IReadOnlyList<NativeCraftingReference>? Definitions = null,
    IReadOnlyList<string>? Categories = null,
    IReadOnlyList<string>? SourceIds = null,
    IReadOnlyList<string>? ProvenanceIds = null,
    IReadOnlyList<NativeCraftingReference>? RequiredProperties = null,
    IReadOnlyList<NativeCraftingMaterialPropertyRequirement>? PropertyRequirements = null);

public enum NativeCraftingMaterialPropertyOrigin { Ordinary, Quirk, Any }
public enum NativeCraftingMaterialPropertyQualification { Recorded, Applicable }

/// <summary>Exact reference, explicit origin and qualification mode. Ordinary
/// includes inherent material properties. Recorded does not prove applicability;
/// Applicable requires independently verified contextual eligibility, not effect
/// application. Both fields are required in explicitly authored entries.</summary>
public sealed record NativeCraftingMaterialPropertyRequirement(NativeCraftingReference Definition,
    NativeCraftingMaterialPropertyOrigin Origin, NativeCraftingMaterialPropertyQualification Qualification);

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
        Func<NativeCraftingMaterialAllocation, NativeCraftingMaterialFacts?>? verifiedFacts = null,
        Func<NativeCraftingMaterialBinding, bool>? validateQuirkProjection = null,
        Func<NativeCraftingMaterialBinding, NativeCraftingProperty, NativeCraftingQuirkOccurrence?, bool?>? verifiedApplicability = null)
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
            var binding = new NativeCraftingMaterialBinding(allocation, definition, req.Reusable, product, facts?.EvidenceId);
            if (selector.RequiredProperties is not null || selector.PropertyRequirements is not null)
            {
                var status = QualifyProperties(selector, binding, facts, validateQuirkProjection, verifiedApplicability);
                if (status != NativeCraftingPlanStatus.Resolved)
                    return Fail(status == NativeCraftingPlanStatus.Ineligible ?
                        "material-properties-mismatch" : "material-properties-unresolved",
                        status == NativeCraftingPlanStatus.Ineligible);
            }

            bindings.Add(binding);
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

    // Shared exact whole-source debit check for procedures that explicitly
    // authorize consuming unique quality state. Not an authorization itself.
    internal static bool WholeConsumption(NativeCraftingMaterialPlan plan, NativeCraftingMaterialBinding material)
    {
        if (plan.Status != NativeCraftingPlanStatus.Resolved || material.Reusable ||
            material.Product is not { } product || !NativeCraftingQuirks.ValidProduct(product) ||
            !NativeCraftingProvenance.Valid(product) || product.Definition != material.Definition)
            return false;
        var allocation = material.Allocation;
        if (allocation.Quantity != product.Quantity || allocation.RetainedQuantity != 0 ||
            plan.Materials.Count(m => m.Allocation.MaterialId == allocation.MaterialId &&
                m.Allocation.ProducerInvocationId == allocation.ProducerInvocationId) != 1)
            return false;
        return allocation.ProducerInvocationId is { } producer
            ? product.ProductId == allocation.MaterialId && plan.IntermediateUses.Count(u =>
                u.UseId == allocation.UseId && u.InvocationId == producer &&
                u.ProductId == allocation.MaterialId && u.Quantity == product.Quantity) == 1
            : plan.Resources.Count(u => u.UseId == allocation.UseId && u.HoldingId == allocation.MaterialId &&
                u.ConsumedQuantity == product.Quantity && u.RetainedQuantity == 0) == 1;
    }

    // Structural attribution only: no quirk rule or effect interpretation.
    // A top-level mirror is an exact copy of one nested property, not another
    // candidate. Reject conflicting IDs, values, definitions or occurrence
    // attribution even if a different property could satisfy the requirement.
    private static List<(NativeCraftingProperty Property, NativeCraftingQuirkOccurrence? Quirk)>?
        PropertyCandidates(NativeCraftingProduct product)
    {
        if (!ValidPropertyList(product.Properties) || product.Quirks is not { Count: <= 128 })
            return null;
        var occurrences = new HashSet<string>(StringComparer.Ordinal);
        var nested = new Dictionary<string, (NativeCraftingProperty Property, NativeCraftingQuirkOccurrence? Quirk)>(
            StringComparer.Ordinal);
        foreach (var quirk in product.Quirks)
        {
            if (quirk is null || !Id(quirk.OccurrenceId) || !occurrences.Add(quirk.OccurrenceId) ||
                !ReferenceValid(quirk.Definition) || !Id(quirk.OriginKind) || !Id(quirk.OriginId) ||
                !ValidPropertyList(quirk.Properties))
                return null;
            foreach (var property in quirk.Properties)
                if (property.SourceOccurrenceId != quirk.OccurrenceId ||
                    !nested.TryAdd(property.PropertyId, (property, quirk)))
                    return null;
        }

        var candidates = nested.Values.ToList();
        foreach (var property in product.Properties)
        {
            if (nested.TryGetValue(property.PropertyId, out var original))
            {
                if (!SameProjection(property, original.Property)) return null;
            }
            else
            {
                if (occurrences.Contains(property.SourceOccurrenceId)) return null;
                candidates.Add((property, null));
            }
        }
        return candidates;
    }

    private static bool ValidPropertyList(IReadOnlyList<NativeCraftingProperty>? properties) =>
        properties is { Count: <= 128 } && properties.All(p => p is not null &&
            Id(p.PropertyId) && ReferenceValid(p.Definition) && Id(p.SourceOccurrenceId) &&
            (p.Value is null || (p.Value.Value.ValueKind != JsonValueKind.Undefined &&
                p.Value.Value.GetRawText().Length <= 65536))) &&
        properties.Select(p => p.PropertyId).Distinct(StringComparer.Ordinal).Count() == properties.Count;

    private static bool SameProjection(NativeCraftingProperty a, NativeCraftingProperty b) =>
        a.PropertyId == b.PropertyId && a.Definition == b.Definition &&
        a.SourceOccurrenceId == b.SourceOccurrenceId &&
        (a.Value is null ? b.Value is null : b.Value is not null &&
            JsonElement.DeepEquals(a.Value.Value, b.Value.Value));

    private static NativeCraftingPlanStatus QualifyProperties(NativeCraftingMaterialSelector selector,
        NativeCraftingMaterialBinding binding, NativeCraftingMaterialFacts? facts,
        Func<NativeCraftingMaterialBinding, bool>? validateQuirkProjection,
        Func<NativeCraftingMaterialBinding, NativeCraftingProperty, NativeCraftingQuirkOccurrence?, bool?>? verifiedApplicability)
    {
        // The legacy flat list establishes recorded reference membership only.
        // It cannot independently prove an occurrence's origin or applicability.
        if (binding.Product is null)
        {
            if (selector.PropertyRequirements is not null || facts?.Properties is null)
                return NativeCraftingPlanStatus.Unresolved;
            return selector.RequiredProperties!.All(facts.Properties.Contains) ?
                NativeCraftingPlanStatus.Resolved : NativeCraftingPlanStatus.Ineligible;
        }

        var candidates = PropertyCandidates(binding.Product);
        if (candidates is null) return NativeCraftingPlanStatus.Unresolved;

        // Legacy references remain recorded membership, without an origin
        // filter. A nested effect and its optional exact mirror are equivalent.
        // A Quirk-owned validator must verify any quirk projection used as proof.
        var requirements = (selector.RequiredProperties ?? []).Select(p =>
            new NativeCraftingMaterialPropertyRequirement(p, NativeCraftingMaterialPropertyOrigin.Any,
                NativeCraftingMaterialPropertyQualification.Recorded))
            .Concat(selector.PropertyRequirements ?? []);
        bool? quirkProjectionValid = null;
        bool unresolved = false, mismatch = false;
        foreach (var requirement in requirements)
        {
            bool eligible = false, unknown = false;
            // An independently qualifying ordinary property need not rely on
            // a quirk whose exact mechanical definition is unavailable.
            foreach (var candidate in candidates.Where(c => c.Property.Definition == requirement.Definition &&
                (requirement.Origin == NativeCraftingMaterialPropertyOrigin.Any ||
                    (requirement.Origin == NativeCraftingMaterialPropertyOrigin.Ordinary && c.Quirk is null) ||
                    (requirement.Origin == NativeCraftingMaterialPropertyOrigin.Quirk && c.Quirk is not null)))
                .OrderBy(c => c.Quirk is not null))
            {
                if (candidate.Quirk is not null)
                {
                    quirkProjectionValid ??= validateQuirkProjection?.Invoke(binding) == true;
                    if (quirkProjectionValid != true) { unknown = true; continue; }
                }
                bool? result = requirement.Qualification == NativeCraftingMaterialPropertyQualification.Recorded ?
                    true : verifiedApplicability?.Invoke(binding, candidate.Property, candidate.Quirk);
                if (result == true) { eligible = true; break; }
                if (result is null) unknown = true;
            }
            if (!eligible)
            {
                // A missing nested match is conclusive only if the complete
                // applicable quirk projection was independently validated.
                // Unknown quirk definitions cannot establish property absence.
                if (requirement.Origin != NativeCraftingMaterialPropertyOrigin.Ordinary &&
                    binding.Product.Quirks.Count > 0)
                {
                    quirkProjectionValid ??= validateQuirkProjection?.Invoke(binding) == true;
                    if (quirkProjectionValid != true) unknown = true;
                }
                if (unknown) unresolved = true;
                else mismatch = true;
            }
        }
        // A confirmed mismatch in another ANDed property does not disguise
        // unsupported evidence. No material consequence is returned either way.
        return unresolved ? NativeCraftingPlanStatus.Unresolved : mismatch ?
            NativeCraftingPlanStatus.Ineligible : NativeCraftingPlanStatus.Resolved;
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
            selector.RequiredProperties is { Count: > 0 } || selector.PropertyRequirements is { Count: > 0 }) &&
        ValidReferences(selector.Definitions) && ValidIds(selector.Categories) &&
        ValidIds(selector.SourceIds) && ValidIds(selector.ProvenanceIds) &&
        ValidReferences(selector.RequiredProperties) && ValidPropertyRequirements(selector.PropertyRequirements) &&
        selector.Definitions?.Count != 0 && selector.Categories?.Count != 0 &&
        selector.SourceIds?.Count != 0 && selector.ProvenanceIds?.Count != 0 &&
        selector.RequiredProperties?.Count != 0 && selector.PropertyRequirements?.Count != 0;
    private static bool ValidPropertyRequirements(IReadOnlyList<NativeCraftingMaterialPropertyRequirement>? values) =>
        values is null || values.Count <= 128 && values.All(r => r is not null &&
            ReferenceValid(r.Definition) && Enum.IsDefined(r.Origin) && Enum.IsDefined(r.Qualification)) &&
            values.Distinct().Count() == values.Count;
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
