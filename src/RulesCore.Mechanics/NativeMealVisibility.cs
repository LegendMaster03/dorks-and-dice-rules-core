using System.Text.Json;

namespace RulesCore.Mechanics;

// A display-only projection, deliberately not a NativeCraftingProduct.
// It cannot be passed back as an authoritative item or allowance receipt.
public sealed record NativeMealVisibleProperty(string Id, NativeCraftingReference Definition, JsonElement? Value);
public sealed record NativeMealVisibleQuirk(string Id, NativeCraftingReference Definition,
    IReadOnlyList<NativeMealVisibleProperty> Effects);
public sealed record NativeMealVisibilityView(string BatchId, NativeCraftingReference Definition, long PortionIndex,
    IReadOnlyList<NativeMealVisibleProperty> Shared, IReadOnlyList<NativeMealVisibleProperty> Individual,
    IReadOnlyList<NativeMealVisibleQuirk> Quirks);

public sealed record NativeMealEffectDisclosure(string QuirkId, string PropertyId);

public static class NativeMealVisibility
{
    /// <summary>The host supplies the exact authorized portion and separate
    /// disclosure decisions for ordinary properties, quirk occurrences and
    /// individual effect properties. Missing disclosure means hidden, never
    /// missing from the authoritative item. No implicit GM/player identity,
    /// discovery event, effect application or persistence is inferred.</summary>
    public static NativeMealVisibilityView? Project(NativeCraftingProduct batch, long portionIndex,
        IReadOnlySet<string> disclosedProperties, IReadOnlySet<string> disclosedQuirks,
        IReadOnlySet<NativeMealEffectDisclosure> disclosedEffects)
    {
        var properties = NativeMealPortions.PropertiesFor(batch, portionIndex);
        if (properties is null || disclosedProperties is null || disclosedQuirks is null ||
            disclosedEffects is null || disclosedProperties.Count > 128 ||
            disclosedQuirks.Count > 128 || disclosedEffects.Count > 16384) return null;
        var quirks = batch.Quirks.ToDictionary(q => q.OccurrenceId, StringComparer.Ordinal);
        var effectIds = batch.Quirks.SelectMany(q => q.Properties.Select(p => p.PropertyId))
            .ToHashSet(StringComparer.Ordinal);
        // Both exact mirrors and occurrence-attributed projections must be
        // excluded from the ordinary-property channel, even after discovery.
        bool Ordinary(NativeCraftingProperty p) =>
            !quirks.ContainsKey(p.SourceOccurrenceId) && !effectIds.Contains(p.PropertyId);
        if (disclosedProperties.Any(id => !batch.Properties.Any(p => p.PropertyId == id && Ordinary(p))) ||
            disclosedQuirks.Any(id => !quirks.ContainsKey(id)) ||
            disclosedEffects.Any(e => e is null || !quirks.TryGetValue(e.QuirkId, out var q) ||
                !q.Properties.Any(p => p.PropertyId == e.PropertyId))) return null;

        static NativeMealVisibleProperty View(NativeCraftingProperty p) =>
            new(p.PropertyId, p.Definition, p.Value?.Clone());
        return new(batch.ProductId, batch.Definition, portionIndex,
            properties.Shared.Where(p => Ordinary(p) && disclosedProperties.Contains(p.PropertyId)).Select(View).ToArray(),
            properties.Individual.Where(p => Ordinary(p) && disclosedProperties.Contains(p.PropertyId)).Select(View).ToArray(),
            batch.Quirks.Where(q => disclosedQuirks.Contains(q.OccurrenceId))
                .Select(q => new NativeMealVisibleQuirk(q.OccurrenceId, q.Definition,
                    q.Properties.Where(p => disclosedEffects.Contains(new(q.OccurrenceId, p.PropertyId))).Select(View).ToArray())).ToArray());
    }
}
