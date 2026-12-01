using System.Security.Cryptography;
using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Reworking replaces the complete existing Manufacturing quality
/// set of an exact authored target. It is not ordinary repair or a first
/// application of quality to a previously quirk-free item.</summary>
public sealed record NativeManufacturingReworkDefinition(NativeCraftingReference Target,
    IReadOnlyList<NativeCraftingReference> ReplaceableQuirks, bool DestroyTargetOnCatastrophe = false);
public sealed record NativeManufacturingReworkSelection(string HoldingId, long Revision);

internal static class NativeManufacturingRework
{
    internal const string TargetKey = "manufacturing-rework-target";
    internal sealed record Target(NativeCraftingExistingItem Item, IReadOnlySet<string> Replace,
        string EventId);
    internal sealed record Selection(NativeCraftingStep? Failure, Target? Value);

    internal static bool Valid(NativeManufacturingReworkDefinition rule) =>
        NativeCraftingQuirks.ValidReference(rule.Target) &&
        rule.ReplaceableQuirks is { Count: > 0 and <= 128 } &&
        rule.ReplaceableQuirks.All(NativeCraftingQuirks.ValidReference) &&
        rule.ReplaceableQuirks.Distinct().Count() == rule.ReplaceableQuirks.Count;

    internal static Selection Select(NativeCraftingScope scope, NativeManufacturingReworkDefinition rule,
        NativeCraftingMaterialPlan materials, string materialEvent, string costEvent)
    {
        Selection Fail(string issue) => new(new(NativeCraftingPlanStatus.Unresolved, issue, [], [], []), null);
        var occurrence = Identity("target", materialEvent, costEvent, scope.Invocation.Id);
        var binding = new NativeCraftingInputBinding(Context: new(MechanicalContext: JsonSerializer.SerializeToElement(new {
            recipe = scope.Recipe!.Reference, invocation = scope.Invocation.Id, rule, materialEvent, costEvent
        })));
        var input = scope.GetInput(TargetKey, occurrence, binding);
        if (input is null)
        {
            if (scope.IsInputOccurrenceCommitted(TargetKey, occurrence) ||
                scope.InputOccurrences(TargetKey).Any(i => i.OccurrenceId == occurrence))
                return Fail("manufacturing-rework-target-invalid");
            return new(new(NativeCraftingPlanStatus.NeedsInput, "manufacturing-rework-target-required", [], [],
                [new(TargetKey, "existing-item-revision", OccurrenceId: occurrence, Binding: binding)]), null);
        }
        if (input.Origin != NativeCraftingInputOrigin.VerifiedChoice || !NativeCraftingQuirks.Id(input.EventId) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingReworkSelection>(input.Value, out var selected) ||
            selected is null || !NativeCraftingQuirks.Id(selected.HoldingId) || selected.Revision < 0)
            return Fail("manufacturing-rework-target-invalid");
        var item = scope.Context.ExistingItems.SingleOrDefault(i => i.HoldingId == selected.HoldingId);
        if (item is null || item.Revision != selected.Revision || item.Product.Definition != rule.Target ||
            item.Product.Kind != NativeCraftingProductKind.Final || item.Product.Quantity != 1 ||
            scope.RemainingHoldingQuantity(item.HoldingId) != 1 || !NativeCraftingQuirks.ValidProduct(item.Product) ||
            materials.Materials.Any(m => m.Allocation.ProducerInvocationId is null && m.Allocation.MaterialId == item.HoldingId))
            return Fail("manufacturing-rework-target-unavailable");
        var replace = item.Product.Quirks.Where(q => q.OriginKind == "manufacturing").ToArray();
        if (replace.Length == 0 || replace.Any(q => !rule.ReplaceableQuirks.Contains(q.Definition)))
            return Fail("manufacturing-rework-occurrences-not-authorized");
        return new(null, new(item, replace.Select(q => q.OccurrenceId).ToHashSet(StringComparer.Ordinal), input.EventId!));
    }

    internal static NativeCraftingStep Resolve(NativeCraftingScope scope, NativeManufacturingReworkDefinition rule,
        Target target, NativeCraftingMaterialPlan materials, NativeCraftingRecipePoolPlan pools,
        NativeManufacturingChecks.Result check, string attempt,
        NativeManufacturingMaterialAuthority? materialAuthority,
        NativeManufacturingQuirkConfiguration? configuration)
    {
        NativeCraftingStep Fail(string issue) => new(NativeCraftingPlanStatus.Unresolved, issue, [], [], []);
        if (check.Outcome is not { } outcome || configuration is null ||
            configuration.Policy.ProcedureId != "manufacturing" || configuration.Policy.RequiresPotencyEvidence)
            return Fail("manufacturing-rework-policy-unresolved");
        if (!outcome.Catastrophic && NativeManufacturingMaterials.Apply(scope, materials,
            new Dictionary<string, NativeCraftingProduct>(), [], [], materialAuthority, null) is null)
            return Fail("manufacturing-rework-material-disposition-unresolved");
        var item = target.Item;
        var result = NativeCraftingQuirkReworking.Resolve(scope, item.HoldingId, item.Revision,
            Identity("change", target.EventId, attempt), NativeCraftingQuirkTransformation.Replace,
            target.Replace, outcome, configuration.Policy, configuration.Rules, attempt,
            NativeManufacturingChecks.QuirkKey, NativeManufacturingChecks.SecondaryKey,
            configuration.Eligible, configuration.Excluded, configuration.Conditions, check.Performer);
        if (result.Status == NativeCraftingPlanStatus.NeedsInput)
            return new(result.Status, result.Reason, [], [], result.RequiredInputs);
        if (result.Status != NativeCraftingPlanStatus.Resolved) return Fail(result.Reason);
        if (result.Catastrophic)
        {
            if (!rule.DestroyTargetOnCatastrophe)
                return Fail("manufacturing-rework-catastrophe-disposition-unresolved");
            return new(NativeCraftingPlanStatus.Resolved, "manufacturing-rework-catastrophic-failure",
                [.. materials.Resources, new(Identity("destroy", target.EventId, attempt), item.HoldingId, 1)],
                [], [], PoolSpends: pools.Spends, IntermediateUses: materials.IntermediateUses,
                Completion: NativeCraftingCompletionKind.Invocation);
        }
        if (result.ItemChange is not { } change) return Fail("manufacturing-rework-result-unresolved");
        var retained = item.Product with {
            Properties = item.Product.Properties.Where(p => !target.Replace.Contains(p.SourceOccurrenceId)).ToArray(),
            Quirks = item.Product.Quirks.Where(q => !target.Replace.Contains(q.OccurrenceId)).ToArray()
        };
        // The shared transformation already validates exact projections and
        // removes only source-attributed mirrors. Verify final applicability
        // of the new Manufacturing quality without claiming a new award.
        if (!NativeManufacturingMaterials.ValidateAfterQuality(scope, [retained], [change.Result], [],
                materialAuthority, configuration, requireInheritedHistory: false))
            return Fail("manufacturing-rework-final-quality-ineligible");
        return new(NativeCraftingPlanStatus.Resolved, "manufacturing-reworked", materials.Resources, [], [],
            PoolSpends: pools.Spends, ItemChanges: [change], IntermediateUses: materials.IntermediateUses,
            Completion: NativeCraftingCompletionKind.Invocation);
    }

    private static string Identity(string kind, params string[] parts) =>
        "manufacturing-rework-" + kind + "-" +
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(parts)));
}
