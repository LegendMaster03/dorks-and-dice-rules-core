using System.Text.Json;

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
public sealed record NativeMealScopedProperties(IReadOnlyList<NativeCraftingProperty> Shared,
    IReadOnlyList<NativeCraftingProperty> Individual);

public static class NativeMealPortions
{
    private const int RangeLimit = 512;
    private const string ScopeKey = "$mealPortionIndex";

    internal static bool HasPortionScope(JsonElement value) => value.ValueKind == JsonValueKind.Object &&
        value.TryGetProperty(ScopeKey, out _);

    internal static JsonElement EncodeIndividual(int index, JsonElement value) =>
        JsonSerializer.SerializeToElement(new Dictionary<string, JsonElement> {
            [ScopeKey] = JsonSerializer.SerializeToElement(index), ["value"] = value.Clone()
        });

    // Individual properties are explicit production metadata. Read them only
    // for a verified portion selection. Never turn them into quirk occurrences.
    public static NativeMealScopedProperties? PropertiesFor(NativeCraftingProduct batch, long index)
    {
        if (!ValidBatch(batch) || index < 0 || index >= batch.Quantity) return null;
        var shared = new List<NativeCraftingProperty>();
        var individual = new List<NativeCraftingProperty>();
        foreach (var property in batch.Properties)
        {
            if (property.Value is not { } value || !HasPortionScope(value))
            {
                shared.Add(property);
                continue;
            }
            if (value.EnumerateObject().Count() != 2 ||
                value.GetProperty(ScopeKey).ValueKind != JsonValueKind.Number ||
                !value.GetProperty(ScopeKey).TryGetInt32(out var position) || position < 0 || position >= batch.Quantity ||
                !value.TryGetProperty("value", out var content) || content.ValueKind != JsonValueKind.Object ||
                !content.EnumerateObject().Any() || HasPortionScope(content) ||
                property.SourceOccurrenceId != batch.ProductId ||
                batch.Quirks.Any(q => q.OccurrenceId == property.SourceOccurrenceId ||
                    q.Properties.Any(p => p.PropertyId == property.PropertyId))) return null;
            if (position == index) individual.Add(property with { Value = content.Clone() });
        }
        return new(shared.ToArray(), individual.ToArray());
    }

    // Called only after validating the complete batch. Preserve the encoded
    // values and attribution while limiting eligibility to the applicable scope.
    internal static NativeCraftingProduct EligibilityProjection(NativeCraftingProduct product,
        NativeCraftingProperty property)
    {
        int? portion = property.Value is { } value && HasPortionScope(value)
            ? value.GetProperty(ScopeKey).GetInt32() : null;
        return product with { Properties = product.Properties.Where(p =>
            p.PropertyId != property.PropertyId &&
            (p.Value is not { } candidate || !HasPortionScope(candidate) ||
                (portion is int index && candidate.GetProperty(ScopeKey).GetInt32() == index))).ToArray() };
    }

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
        NativeCraftingQuirks.ValidProduct(batch) && NativeCraftingProvenance.Valid(batch!) && batch!.Kind == NativeCraftingProductKind.Final &&
        batch.Quantity <= int.MaxValue && batch.RecoverySourceId is null;

    private static bool ValidRange(NativeCraftingProduct batch, NativeMealPortionRange? range) =>
        range is not null && range.BatchId == batch.ProductId && range.Definition == batch.Definition &&
        range.First >= 0 && range.Quantity > 0 && range.First <= batch.Quantity &&
        range.Quantity <= batch.Quantity - range.First;
}
