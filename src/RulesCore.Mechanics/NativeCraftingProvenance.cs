using System.Security.Cryptography;
using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Immutable originating production facts. ProductId is the producing
/// projection identity, not a mutable destination holding. Recipe null explicitly
/// denotes recipe-free production. Current item revision is bound by the
/// existing independently verified NativeCraftingExistingItem envelope.</summary>
public sealed record NativeCraftingProductionReceipt(string ReceiptId, Guid OperationId,
    string InvocationId, string ProcedureId, NativeCraftingReference? Recipe,
    string ProducingProductId, string AttemptId, string PolicyId,
    NativeCraftingPotencyResult? Potency, int EffectiveBoonAllowance,
    IReadOnlyList<string> GeneratedOccurrenceIds, string? OriginalAllowanceReceiptId = null);

public static class NativeCraftingProvenance
{
    private static string Identity(NativeCraftingProductionReceipt receipt) =>
        "production-" + Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            receipt with { ReceiptId = "" })));

    private static bool ValidReceipt(NativeCraftingProductionReceipt? r) =>
        r is not null && r.OperationId != Guid.Empty &&
        NativeCraftingQuirks.Id(r.InvocationId) && NativeCraftingQuirks.Id(r.ProcedureId) &&
        (r.Recipe is null || NativeCraftingQuirks.ValidReference(r.Recipe)) &&
        NativeCraftingQuirks.Id(r.ProducingProductId) && NativeCraftingQuirks.Id(r.AttemptId) &&
        NativeCraftingQuirks.Id(r.PolicyId) && r.EffectiveBoonAllowance is >= 0 and <= 128 &&
        (r.Potency is null || NativeCraftingPotency.ValidResult(r.Potency) &&
            r.EffectiveBoonAllowance <= r.Potency.TotalBoonAllowance) &&
        r.GeneratedOccurrenceIds is { Count: <= 128 } &&
        r.GeneratedOccurrenceIds.All(NativeCraftingQuirks.Id) &&
        r.GeneratedOccurrenceIds.SequenceEqual(r.GeneratedOccurrenceIds.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)) &&
        r.ReceiptId == Identity(r);

    /// <summary>Structural receipt and occurrence integrity. Legacy projections
    /// can omit the new metadata, but do not thereby establish historical
    /// allowance. The authority must independently verify saved item state.</summary>
    public static bool Valid(NativeCraftingProduct product)
    {
        var receipts = product.ProductionReceipts ?? [];
        var applicable = product.ApplicableAllowanceReceiptIds ?? [];
        if (receipts.Count > 128 || applicable.Count > 128 ||
            receipts.Any(r => !ValidReceipt(r)) ||
            receipts.Select(r => r.ReceiptId).Distinct(StringComparer.Ordinal).Count() != receipts.Count ||
            applicable.Distinct(StringComparer.Ordinal).Count() != applicable.Count ||
            receipts.SelectMany(r => r.GeneratedOccurrenceIds).Distinct(StringComparer.Ordinal).Count() !=
                receipts.Sum(r => r.GeneratedOccurrenceIds.Count)) return false;
        var byId = receipts.ToDictionary(r => r.ReceiptId, StringComparer.Ordinal);
        foreach (var r in receipts)
        {
            if (r.OriginalAllowanceReceiptId is { } original &&
                (!byId.TryGetValue(original, out var origin) || origin.OriginalAllowanceReceiptId is not null ||
                 origin.Potency is null || origin.Potency != r.Potency ||
                 origin.ProcedureId != r.ProcedureId ||
                 r.EffectiveBoonAllowance > origin.EffectiveBoonAllowance)) return false;
        }
        // Production never establishes two simultaneously applicable
        // allowances for one procedure. The persisted projection must enforce
        // the same invariant, while preserving any number of historical receipts.
        var applicableProcedures = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in applicable)
            if (!NativeCraftingQuirks.Id(id) || !byId.TryGetValue(id, out var r) ||
                r.Potency is null || r.OriginalAllowanceReceiptId is not null ||
                !applicableProcedures.Add(r.ProcedureId)) return false;
        foreach (var q in product.Quirks)
        {
            if (q.ProducerReceiptId is { } id)
            {
                if (!byId.TryGetValue(id, out var r) || r.ProcedureId != q.OriginKind ||
                    r.InvocationId != q.OriginId || !r.GeneratedOccurrenceIds.Contains(q.OccurrenceId, StringComparer.Ordinal))
                    return false;
            }
            else if (receipts.Any(r => r.GeneratedOccurrenceIds.Contains(q.OccurrenceId, StringComparer.Ordinal)))
                return false;
        }
        return true;
    }

    public static NativeCraftingProductionReceipt? ApplicableAllowance(NativeCraftingProduct product,
        string receiptId, string procedureId)
    {
        if (!Valid(product) || !(product.ApplicableAllowanceReceiptIds ?? []).Contains(receiptId, StringComparer.Ordinal))
            return null;
        return (product.ProductionReceipts ?? []).SingleOrDefault(r => r.ReceiptId == receiptId &&
            r.ProcedureId == procedureId && r.Potency is not null);
    }

    public static string? OriginalAllowanceFor(NativeCraftingProduct product, NativeCraftingQuirkOccurrence occurrence)
    {
        var receipt = (product.ProductionReceipts ?? []).SingleOrDefault(r => r.ReceiptId == occurrence.ProducerReceiptId);
        return receipt?.Potency is null ? null : receipt.OriginalAllowanceReceiptId ?? receipt.ReceiptId;
    }

    // A compiled producer that does not invoke quirk resolution still
    // records its own operation/recipe identity. This records no allowance
    // and does not reinterpret inherited production receipts as its own.
    internal static NativeCraftingProduct? RecordUnmodifiedProduction(
        NativeCraftingScope scope, NativeCraftingProduct product, string procedureId,
        string attemptId, string policyId)
    {
        if (scope.OperationId == Guid.Empty || !NativeCraftingQuirks.Id(procedureId) ||
            (scope.Recipe?.ProcedureId ?? scope.Invocation.Selection.ProcedureId) != procedureId ||
            !NativeCraftingQuirks.Id(attemptId) || !NativeCraftingQuirks.Id(policyId) ||
            !NativeCraftingQuirks.ValidProduct(product) || !Valid(product)) return null;
        return Record(scope, product, product.Quirks,
            new(policyId, procedureId, "no-generation", 0, 0),
            attemptId, null, 0, null, false);
    }

    // Called by compiled production after the full outcome is known.
    // A successful zero-quirk result still receives a receipt.
    internal static NativeCraftingProduct? Record(NativeCraftingScope scope, NativeCraftingProduct original,
        IReadOnlyList<NativeCraftingQuirkOccurrence> resolved, NativeCraftingQuirkPolicy policy,
        string attemptId, NativeCraftingPotencyResult? potency, int allowance,
        string? originalAllowanceReceiptId, bool establishAllowance)
    {
        if (!Valid(original)) return null;
        var existingIds = original.Quirks.Select(q => q.OccurrenceId).ToHashSet(StringComparer.Ordinal);
        var generated = resolved.Where(q => !existingIds.Contains(q.OccurrenceId))
            .Select(q => q.OccurrenceId).Order(StringComparer.Ordinal).ToArray();
        var r = new NativeCraftingProductionReceipt("", scope.OperationId, scope.Invocation.Id,
            policy.ProcedureId, scope.Recipe?.Reference, original.ProductId, attemptId, policy.Id,
            potency, allowance, Array.AsReadOnly(generated), originalAllowanceReceiptId);
        r = r with { ReceiptId = Identity(r) };
        var applicable = (original.ApplicableAllowanceReceiptIds ?? []).ToList();
        if (originalAllowanceReceiptId is not null)
        {
            if (establishAllowance || ApplicableAllowance(original, originalAllowanceReceiptId, policy.ProcedureId) is null)
                return null;
        }
        else if (establishAllowance && potency is not null)
        {
            if (applicable.Any(id => ApplicableAllowance(original, id, policy.ProcedureId) is not null)) return null;
            applicable.Add(r.ReceiptId);
        }
        var product = original with {
            Quirks = resolved.Select(q => existingIds.Contains(q.OccurrenceId) ? q :
                q with { ProducerReceiptId = r.ReceiptId }).ToArray(),
            ProductionReceipts = [.. original.ProductionReceipts ?? [], r],
            ApplicableAllowanceReceiptIds = applicable.ToArray()
        };
        return Valid(product) ? product : null;
    }

    /// <summary>Transfer one selected occurrence's immutable producing receipt
    /// and its original allowance chain. This does not authorize applicability
    /// of that historical allowance on the destination.</summary>
    public static NativeCraftingProduct? TransferOccurrence(NativeCraftingProduct source,
        NativeCraftingQuirkOccurrence occurrence, NativeCraftingProduct destination)
    {
        if (!Valid(source) || !source.Quirks.Contains(occurrence)) return null;
        if (occurrence.ProducerReceiptId is not { } id)
            return Valid(destination) ? destination : null;
        var receipt = (source.ProductionReceipts ?? []).Single(r => r.ReceiptId == id);
        var additions = new List<NativeCraftingProductionReceipt> { receipt };
        if (receipt.OriginalAllowanceReceiptId is { } original)
            additions.Add(source.ProductionReceipts!.Single(r => r.ReceiptId == original));
        var all = new Dictionary<string, NativeCraftingProductionReceipt>(StringComparer.Ordinal);
        foreach (var r in destination.ProductionReceipts ?? [])
            if (!ValidReceipt(r) || !all.TryAdd(r.ReceiptId, r)) return null;
        foreach (var r in additions)
        {
            if (all.TryGetValue(r.ReceiptId, out var prior))
            {
                if (!ValidReceipt(prior) || Identity(prior) != Identity(r)) return null;
            }
            else all.Add(r.ReceiptId, r);
        }
        var result = destination with { ProductionReceipts = all.Values.ToArray() };
        return Valid(result) ? result : null;
    }
}
