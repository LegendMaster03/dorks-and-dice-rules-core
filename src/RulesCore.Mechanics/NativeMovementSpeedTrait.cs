using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Already active, owner-verified non-equipment occurrence of an
/// admitted canonical Speed trait. Not acquisition, activation or payment.
/// The receiving owner verifies the complete applicable current occurrences
/// and excludes these contributions from ordinary adjustments.</summary>
public sealed record NativeMovementSpeedTraitOccurrence(string TraitId, string SourceId, string OccurrenceId,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);

internal enum NativeMovementSpeedTraitOperation { Subtract, Multiply }
internal sealed record NativeMovementSpeedTraitComponent(string TraitId,
    NativeMovementSpeedTraitOperation Operation, decimal Value);

/// <summary>Source-neutral bounded Speed component. The two admitted definitions
/// retain their established rules; no other trait is inferred from prose, and
/// distinct definitions are not assumed to share stacking policy.</summary>
internal static class NativeMovementSpeedTrait
{
    internal const string Slow = "trait.equipment.slow";
    internal const string Hamstring = "trait.equipment.hamstring";

    internal static bool TryRead(NativeCatalogSnapshot? catalog, string traitId,
        [NotNullWhen(true)] out NativeMovementSpeedTraitComponent? component)
    {
        component = null;
        if (traitId is not (Slow or Hamstring) || catalog is null ||
            !catalog.TryGetById(traitId, out var definition) ||
            !NativeTraitDefinitionCatalog.IsTrait(definition) ||
            definition.Definition.EnumerateObject().Count(p => p.Name == "speedEffect") != 1 ||
            !definition.Definition.TryGetProperty("speedEffect", out var effect) ||
            effect.ValueKind != JsonValueKind.Object ||
            effect.EnumerateObject().Count() != 3 ||
            effect.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != 3 ||
            !effect.TryGetProperty("operation", out var operation) || operation.ValueKind != JsonValueKind.String ||
            !effect.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Number ||
            !value.TryGetDecimal(out var amount) ||
            !effect.TryGetProperty("stacking", out var stacking) || stacking.ValueKind != JsonValueKind.String)
            return false;
        if (traitId == Slow && operation.GetString() == "subtract" &&
            amount == 10m && stacking.GetString() == "strongest-same-trait")
            component = new(traitId, NativeMovementSpeedTraitOperation.Subtract, amount);
        else if (traitId == Hamstring && operation.GetString() == "multiply" &&
            amount == 0.5m && stacking.GetString() == "once-same-trait")
            component = new(traitId, NativeMovementSpeedTraitOperation.Multiply, amount);
        return component is not null;
    }

    // Terms from source-specific receiving procedures are combined here once.
    // The source owners retain all provenance, timing and payment evidence.
    internal static decimal Apply(decimal baseSpeed, IReadOnlyList<NativeMovementSpeedTraitComponent> components)
    {
        var distinct = components.DistinctBy(c => c.TraitId).ToArray();
        var speed = Math.Max(0m, baseSpeed - distinct.Where(c =>
            c.Operation == NativeMovementSpeedTraitOperation.Subtract).Sum(c => c.Value));
        foreach (var factor in distinct.Where(c => c.Operation == NativeMovementSpeedTraitOperation.Multiply))
            speed *= factor.Value;
        return speed;
    }
}
