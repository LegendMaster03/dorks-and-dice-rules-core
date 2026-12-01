namespace RulesCore.Mechanics;

/// <summary>A range of portions in one immutable production batch. Positions
/// are zero-based, half-open. This is metadata for existing inventory holdings,
/// not an inventory or a new independently generated crafting product.</summary>
public sealed record NativeMealPortionRange(string BatchId, NativeCraftingReference Definition,
    long First, long Quantity);

public sealed record NativeMealPortionSelection(NativeCraftingProduct Batch,
    IReadOnlyList<NativeMealPortionRange> Selected,
    IReadOnlyList<NativeMealPortionRange> Remaining, long Quantity);

/// <summary>Shared Recipe/Wild Cooking portion reference arithmetic. The
/// caller supplies the independently verified immutable original batch and
/// available ranges from current item holdings. These pure functions never
/// authenticate ownership, spend inventory, award effects, or persist ranges.</summary>
public static class NativeMealPortions
{
    private const int RangeLimit = 512;

    public static NativeMealPortionRange? Initial(NativeCraftingProduct batch) =>
        ValidBatch(batch) ? new(batch.ProductId, batch.Definition, 0, batch.Quantity) : null;

    public static IReadOnlyList<NativeMealPortionRange>? Split(NativeCraftingProduct batch,
        NativeMealPortionRange source, long firstQuantity)
    {
        if (!ValidBatch(batch) || !ValidRange(batch, source) ||
            firstQuantity <= 0 || firstQuantity >= source.Quantity) return null;
        return [source with { Quantity = firstQuantity },
            source with { First = source.First + firstQuantity, Quantity = source.Quantity - firstQuantity }];
    }

    /// <summary>Project a nonoverlapping selection against exact available
    /// ranges. The batch projection (including properties and quirks) appears
    /// once, unchanged. No per-portion copies of its occurrences are made.
    /// A host must bind the selected ranges to exact holding revisions and
    /// apply debits and range changes atomically with consumption event use.</summary>
    public static NativeMealPortionSelection? Select(NativeCraftingProduct batch,
        IReadOnlyList<NativeMealPortionRange> available, IReadOnlyList<NativeMealPortionRange> requested)
    {
        if (!ValidBatch(batch) || available is null || requested is null ||
            available.Count > RangeLimit || requested.Count is < 1 or > RangeLimit ||
            !Disjoint(batch, available) || !Disjoint(batch, requested)) return null;
        var stock = available.OrderBy(p => p.First).ToArray();
        var selections = requested.OrderBy(p => p.First).ToArray();
        var remaining = new List<NativeMealPortionRange>();
        int next = 0;
        long quantity = 0;
        foreach (var range in stock)
        {
            var end = range.First + range.Quantity;
            var cursor = range.First;
            while (next < selections.Length && selections[next].First < end)
            {
                var selected = selections[next++];
                if (selected.First < cursor || selected.First + selected.Quantity > end) return null;
                if (cursor < selected.First)
                    remaining.Add(range with { First = cursor, Quantity = selected.First - cursor });
                cursor = selected.First + selected.Quantity;
                quantity += selected.Quantity;
            }
            if (cursor < end) remaining.Add(range with { First = cursor, Quantity = end - cursor });
        }
        if (next != selections.Length || remaining.Count > RangeLimit) return null;
        return new(batch, selections, remaining.ToArray(), quantity);
    }

    private static bool Disjoint(NativeCraftingProduct batch, IReadOnlyList<NativeMealPortionRange> ranges)
    {
        if (ranges.Any(r => !ValidRange(batch, r))) return false;
        long end = 0;
        foreach (var range in ranges.OrderBy(r => r.First))
        {
            if (range.First < end) return false;
            end = range.First + range.Quantity;
        }
        return true;
    }

    private static bool ValidBatch(NativeCraftingProduct? batch) =>
        NativeCraftingQuirks.ValidProduct(batch) && batch!.Kind == NativeCraftingProductKind.Final &&
        batch.Quantity <= int.MaxValue && batch.RecoverySourceId is null;

    private static bool ValidRange(NativeCraftingProduct batch, NativeMealPortionRange? range) =>
        range is not null && range.BatchId == batch.ProductId && range.Definition == batch.Definition &&
        range.First >= 0 && range.Quantity > 0 && range.First <= batch.Quantity &&
        range.Quantity <= batch.Quantity - range.First;
}
