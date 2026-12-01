namespace RulesCore.Mechanics;

/// <summary>Explicit check-to-output mapping. Each output is a singular item,
/// not a stack receiving copies of one occurrence. Multiple checks may target
/// the same item in authored check order. A catastrophe fails the entire
/// operation; partial successful units require separate stages/boundaries.</summary>
public sealed record NativeManufacturingCheckDestination(string CheckId, string OutputId, string? StageId = null);

internal static class NativeManufacturingQualityPlan
{
    internal sealed record Entry(string OutputId, string Attempt, NativeManufacturingChecks.Result Result);
    internal sealed record Resolution(NativeCraftingPlanStatus Status, string Reason,
        IReadOnlyList<Entry> Entries, IReadOnlyList<NativeCraftingInput>? Inputs = null)
    {
        internal bool Catastrophic => Entries.Any(e => e.Result.Outcome?.Catastrophic == true);
        internal Entry? SingleOutcome(string outputId) => Entries.Where(e => e.OutputId == outputId).Take(2).ToArray() is { Length: 1 } one ? one[0] : null;
    }

    internal static bool ValidDestinations(NativeManufacturingCheckDestination[] mappings) =>
        mappings.Length <= 128 && mappings.All(m => m is not null &&
            NativeCraftingQuirks.Id(m.CheckId) && NativeCraftingQuirks.Id(m.OutputId) &&
            (m.StageId is null || NativeCraftingQuirks.Id(m.StageId))) &&
        mappings.Select(m => (m.StageId, m.CheckId)).Distinct().Count() == mappings.Length;

    internal static bool Valid(IReadOnlyList<NativeCraftingRecipeCheckDefinition> checks,
        IReadOnlyList<NativeCraftingRecipeProductDefinition> products,
        IReadOnlyList<NativeManufacturingCheckDestination> mappings)
    {
        if (checks.Count == 0) return mappings.Count == 0;
        if (checks.Count > 128 || checks.Any(c => c.InputKey != NativeManufacturingChecks.CheckKey) ||
            checks.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() != checks.Count)
            return false;
        if (mappings.Count == 0)
            return checks.Count == 1 && products.Count == 1 && products[0].Quantity == 1;
        if (mappings.Count != checks.Count ||
            checks.Any(c => mappings.Count(m => m.CheckId == c.Id) != 1) ||
            mappings.Any(m => !products.Any(p => p.Id == m.OutputId && p.Quantity == 1)))
            return false;
        // A margin-derived property must have exactly one source check.
        return products.All(p => p.Properties?.Any(prop => prop.Derivation.Key == "outcome-margin") != true ||
            mappings.Count(m => m.OutputId == p.Id) == 1);
    }

    internal static Resolution Resolve(NativeCraftingScope scope, NativeCraftingRecipeDefinitionPolicy policy,
        IReadOnlyList<NativeCraftingRecipeCheckDefinition> checks,
        IReadOnlyList<NativeCraftingRecipeProductDefinition> products,
        IReadOnlyList<NativeManufacturingCheckDestination> mappings,
        Func<NativeCraftingRecipeCheckDefinition, string> attemptId, string? activityAbility,
        bool planning = false, IReadOnlyList<string>? cohort = null)
    {
        if (!Valid(checks, products, mappings))
            return new(NativeCraftingPlanStatus.Unresolved, "manufacturing-check-destination-invalid", []);
        var entries = new List<Entry>();
        foreach (var check in checks)
        {
            var attempt = attemptId(check);
            var result = NativeManufacturingChecks.Resolve(scope, policy, check, attempt, activityAbility, planning, cohort);
            if (result.Status != NativeCraftingPlanStatus.Resolved || result.Outcome is null)
                return new(result.Status, result.Reason, [], result.Inputs);
            entries.Add(new(mappings.Count == 0 ? products[0].Id : mappings.Single(m => m.CheckId == check.Id).OutputId,
                attempt, result));
            // Later checks are not rolled after a resolved catastrophic abort.
            if (result.Outcome.Catastrophic) break;
        }
        return new(NativeCraftingPlanStatus.Resolved, "manufacturing-checks-resolved", entries);
    }

    // Checked products already have a receipt if quality generated quirks.
    // Every other completed output still needs its own producer identity,
    // independently of any receipts carried by transferred occurrences.
    internal static bool CompleteProvenance(NativeCraftingScope scope,
        List<NativeCraftingProduct> products)
    {
        for (var i = 0; i < products.Count; i++)
        {
            var product = products[i];
            if ((product.ProductionReceipts ?? []).Any(r => r.OperationId == scope.OperationId &&
                r.InvocationId == scope.Invocation.Id && r.ProcedureId == "manufacturing" &&
                r.Recipe == scope.Recipe?.Reference && r.ProducingProductId == product.ProductId))
                continue;
            var recorded = NativeCraftingProvenance.RecordUnmodifiedProduction(scope, product,
                "manufacturing", product.ProductId, "manufacturing.production.no-generation-v1");
            if (recorded is null) return false;
            products[i] = recorded;
        }
        return true;
    }

    internal static NativeCraftingStep? Apply(NativeCraftingScope scope, Resolution resolved,
        IReadOnlyList<NativeCraftingRecipeProductDefinition> authored, List<NativeCraftingProduct> products,
        NativeManufacturingQuirkConfiguration? configuration)
    {
        foreach (var entry in resolved.Entries)
        {
            var index = authored.Select((p, i) => (p.Id, Index: i)).Single(p => p.Id == entry.OutputId).Index;
            var target = new List<NativeCraftingProduct> { products[index] };
            if (NativeManufacturingChecks.ApplyQuality(scope, target, entry.Result, entry.Attempt, _ => configuration) is { } failure)
                return failure;
            products[index] = target[0];
        }
        return null;
    }
}
