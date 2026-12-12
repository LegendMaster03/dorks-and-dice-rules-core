using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Current handling facts supplied by the owning physical/combat
/// evaluator for this item and wielder. Null means unresolved, not false.
/// Required hands accounts for both construction and relative handling;
/// hands used is the actual current configuration.</summary>
internal sealed record NativeEquipmentHandlingFacts(
    bool? Heavy = null, bool? Light = null, bool? Oversized = null,
    int? RequiredHands = null, int? HandsUsed = null)
{
    internal bool TryResolve(out IReadOnlyDictionary<string, bool> facts)
    {
        var values = new Dictionary<string, bool>(StringComparer.Ordinal);
        facts = values;
        if (Heavy == true && Light == true || RequiredHands is < 0 ||
            HandsUsed is < 0 || (RequiredHands is int required &&
            HandsUsed is int used && used < required))
            return false;
        Add("equipment.handling.heavy", Heavy);
        Add("equipment.handling.light", Light);
        Add("equipment.handling.oversized", Oversized);
        Add("equipment.handling.two-hands-required",
            RequiredHands is int r ? r == 2 : null);
        Add("equipment.handling.two-handed-grip",
            HandsUsed is int h ? h == 2 : null);
        Add("equipment.handling.one-handed-grip",
            HandsUsed is int one ? one == 1 : null);
        return true;

        void Add(string id, bool? value)
        {
            if (value is bool known) values.Add(id, known);
        }
    }
}

public sealed partial class NativeEquipmentQualifications
{
    /// <summary>Trusted actual-item projection. The owning application must
    /// independently reload the selected holding, its current revision and
    /// product, and verify that the handling assessment belongs to the same
    /// wielder, item and configuration. Structural checks here are not proof
    /// of ownership or authorization. No public input accepts this context.</summary>
    internal NativeEquipmentTrainingProfile DescribeResolvedEquipment(
        NativeEquipmentQualificationProjection projection, string equipmentId,
        NativeEquipmentHandlingFacts handling,
        NativeCraftingExistingItem? craftedItem = null)
    {
        if (handling is null || !handling.TryResolve(out var facts))
            return Failure("invalid-equipment-handling", "handling");

        var sources = new List<NativeTraitGrantSource>();
        if (craftedItem is not null)
        {
            var product = craftedItem.Product;
            if (!NativeCraftingQuirks.Id(craftedItem.HoldingId) ||
                craftedItem.Revision < 0 || !NativeCraftingQuirks.ValidProduct(product) ||
                !NativeCraftingProvenance.Valid(product) ||
                product.Quantity != 1 || product.Kind != NativeCraftingProductKind.Final ||
                !TryNativeReference(product.Definition, out var item) ||
                item.Category != "item" || item.Id != equipmentId)
                return Failure("unresolved-crafted-equipment", equipmentId);

            // Only current surviving properties contribute. An ordinary
            // property mirrored in a quirk contributes once. The existing
            // crafting validator rejects conflicting mirrors.
            var properties = product.Properties.Concat(product.Quirks.SelectMany(q => q.Properties))
                .DistinctBy(p => p.PropertyId, StringComparer.Ordinal);
            foreach (var property in properties)
            {
                if (!TryNativeReference(property.Definition, out var definition) ||
                    !NativeTraitGrantCatalog.TryReadGrants(definition.Definition, out var grants))
                    return Failure("unresolved-equipment-property", property.PropertyId);

                // A retained property may itself be a canonical trait. Its
                // inheritance follows the same graph as any other trait.
                // Otherwise its definition supplies ordinary direct grants.
                // Preserve existing implicit retained-property eligibility here;
                // a structural reference is not evidence of an acquired property.
                bool implicitProperty = NativeTraitDefinitionCatalog.IsTrait(definition) &&
                    !NativeTraitDefinitionCatalog.TryReadBiologicalUsage(catalog, definition.Id, out _) &&
                    !NativeTraitDefinitionCatalog.TryReadConstructUsage(catalog, definition.Id, out _);
                IReadOnlyList<NativeTraitGrant> direct = implicitProperty
                    ? [new NativeTraitGrant(definition.Id)] : grants;
                if (direct.Count != 0)
                    sources.Add(new(definition.Id, property.PropertyId, direct));
            }
        }

        // Resolve conditional training only after verifying the surviving
        // property occurrences. The same sources then supply final traits.
        var coverage = CoversCore(projection, equipmentId, facts, sources);
        if (coverage.Status != "resolved")
            return new(coverage, new("unresolved", [], coverage.Issues));
        return new(coverage, ResolveEquipmentTraits(equipmentId, coverage.TrainingLevel, facts, sources));

        NativeEquipmentTrainingProfile Failure(string code, string path)
        {
            var issues = new NativeIssue[] { new(code, path,
                "Current equipment property or handling evidence is incomplete or invalid.") };
            return new(new("unresolved", null, [], issues), new("unresolved", [], issues));
        }
    }

    // Match the explicit native crafting reference conventions used by the
    // catalog and recipe compiler; never reinterpret foreign/stale references
    // as current definitions based solely on an ID or display name.
    private bool TryNativeReference(NativeCraftingReference reference, out NativeRuleEntity entity)
    {
        entity = null!;
        if (reference.Revision != catalog.Fingerprint ||
            !catalog.TryGetById(reference.DefinitionId, out var candidate) ||
            candidate is null ||
            (reference.SourceId != candidate.RulesetId &&
             reference.SourceId != candidate.RulesetId + ":" + candidate.SourcePath))
            return false;
        entity = candidate;
        return true;
    }
}
