using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Optimistic revisions independently verified at the installation
/// boundary and checked again by the consumer's atomic transaction.</summary>
public sealed record NativeConstructInstallationRevisions(long Character, long Origin,
    long OperatingState, long Inventory, long Resources);

public sealed record NativeConstructInstallationSelection(string InstanceId, string AcquisitionId,
    string HoldingId, long ItemRevision, string ProductId, string SlotId = "component");

// A retirement is an independently authorized disposition of an installed
// occurrence. It does not imply physical destruction, salvage, transfer or
// reusable inventory. Preserve historical occurrence and acquisition IDs.
public sealed record NativeConstructInstallationRetirement(string InstanceId, string SlotId,
    string InstalledOccurrenceId, NativeCraftingReference Definition, string EvidenceId);

public sealed record NativeConstructInstallationRequest(string RulesetId, string Fingerprint,
    string CharacterId, NativeConstructInstallationRevisions Revisions, string EventId,
    NativeConstructAssemblyRequest TargetAssembly, NativeOriginProposal TargetProposal,
    IReadOnlyList<NativeConstructInstallationSelection> Selections,
    NativeConstructSourceMigrationEvidence? SourceMigration = null,
    IReadOnlyList<NativeConstructInstallationRetirement>? Retirements = null);

/// <summary>A current, independently verified, committed acquisition of an
/// uninstalled singular component. The authority must bind the source policy,
/// exact material selection, receipt, product and holding revision to the
/// original acquisition, not reconstruct them from the installation request.</summary>
public sealed record NativeConstructAcquiredComponent(string AcquisitionId,
    NativeCraftingExistingItem Item, string ComponentId, string? VariantId,
    IReadOnlyDictionary<string, string>? MaterialSlots, NativeConstructManufacturingPolicy? Policy,
    NativeConstructExternalAcquisitionEvidence? ExternalEvidence = null, string? CompilationId = null);

/// <summary>Separate independently authenticated acquisition (e.g. purchase
/// or transfer). The authority verifies the completed transaction, physical
/// configuration and ownership. A quote or arbitrary item ID is not evidence.
/// No pricing, trade or transfer policy is introduced by this record.</summary>
public sealed record NativeConstructExternalAcquisitionEvidence(string EvidenceId,
    NativeCraftingReference Source, string ProductId, NativeCraftingReference Component,
    NativeCraftingReference? RetainedCompositionProperty);

/// <summary>Authority loads one exact independently approved installation
/// event and current state. Acquisition availability and spent occurrence IDs
/// must be checked against all relevant characters/inventories, not merely
/// the target's local history. No client-supplied proof is sufficient.</summary>
public sealed record NativeConstructInstallationAuthorization(
    NativeConstructInstallationRequest AuthorizedRequest,
    NativeConstructInstallationRevisions CurrentRevisions,
    NativeConstructOriginConstructionResult ExistingConstruction, NativeOriginProfile ExistingProfile,
    IReadOnlyList<NativeConstructAcquiredComponent> Acquisitions,
    IReadOnlySet<string> ConsumedAcquisitionIds, IReadOnlySet<string> InstalledProductIds,
    IReadOnlySet<string> CommittedInstallationEventIds, string EvidenceId,
    IReadOnlyList<NativeConstructInstallationRetirement>? VerifiedRetirements = null);

public interface INativeConstructInstallationAuthority
{
    NativeConstructInstallationAuthorization? Load(NativeConstructInstallationRequest request);
}

/// <summary>Consume one verified uninstalled occurrence into the named
/// installation. Not a general inventory persistence mechanism.</summary>
public sealed record NativeConstructInstallationDebit(string InstanceId, string AcquisitionId,
    string HoldingId, long ExpectedItemRevision, string ProductId, string? ProductionReceiptId,
    long Quantity = 1, string SlotId = "component", string? AcquisitionEvidenceId = null);

public sealed record NativeConstructInstallationPlan(bool CanApply,
    NativeConstructInstallationRequest Request, string? AuthorityEvidenceId,
    NativeConstructModificationPlan? Modification, IReadOnlyList<NativeConstructInstallationDebit> Debits,
    string? Issue, IReadOnlyList<NativeConstructInstallationRetirement>? Retirements = null);

/// <summary>Verified hardware and option installation boundary. Removal and
/// replacement require exact independently approved retirement evidence. Existing trusted modification mechanics
/// remain the sole owner of resulting Origin and operating characteristics.</summary>
public sealed class NativeConstructInstallationPlanner(NativeCatalogSnapshot catalog)
{
    public NativeConstructInstallationPlan Plan(NativeConstructInstallationRequest request,
        INativeConstructInstallationAuthority authority)
    {
        NativeConstructInstallationPlan Fail(string issue) => new(false, request, null, null, [], issue);
        if (request.RulesetId != catalog.RulesetId || request.Fingerprint != catalog.Fingerprint ||
            !NativeCraftingQuirks.Id(request.CharacterId) || !NativeCraftingQuirks.Id(request.EventId) ||
            request.Revisions is not { Character: >= 0, Origin: >= 0, OperatingState: >= 0,
                Inventory: >= 0, Resources: >= 0 } ||
            request.TargetAssembly is not { InitialConstruction: false, InitialAllowance: null } ||
            request.TargetAssembly.Components is not { Count: <= 256 } target ||
            request.TargetProposal is null || request.Selections is not { Count: <= 256 } ||
            (request.Retirements?.Count ?? 0) > 256 ||
            request.Selections.Count == 0 && (request.Retirements?.Count ?? 0) == 0)
            return Fail("construct-installation-request-invalid");
        var verified = authority.Load(request);
        if (verified is null || !NativeCraftingQuirks.Id(verified.EvidenceId) ||
            !Same(verified.AuthorizedRequest, request) || verified.CurrentRevisions != request.Revisions ||
            verified.ExistingConstruction?.IsMechanicallyAuthorized != true ||
            verified.ExistingConstruction.OperatingSession is not { } session || verified.ExistingProfile is null ||
            verified.Acquisitions is null || verified.ConsumedAcquisitionIds is null ||
            verified.InstalledProductIds is null || verified.CommittedInstallationEventIds is null)
            return Fail("construct-installation-authorization-unresolved");
        if (verified.CommittedInstallationEventIds.Contains(request.EventId))
            return Fail("construct-installation-event-duplicate");
        if (target.Any(x => x is null || !NativeCraftingQuirks.Id(x.InstanceId)) ||
            target.Select(x => x.InstanceId).Distinct(StringComparer.Ordinal).Count() != target.Count)
            return Fail("construct-installation-target-invalid");

        var oldParts = session.Installation.Components.ToDictionary(x => x.InstanceId, StringComparer.Ordinal);
        var newParts = target.ToDictionary(x => x.InstanceId, StringComparer.Ordinal);
        // A replacement base component must use a new instance identity. The
        // retired physical occurrence must not become a different component
        // through reuse of its instance ID. Option replacement is independent.
        if (oldParts.Any(x => newParts.TryGetValue(x.Key, out var part) && !SameBaseHardware(x.Value, part)))
            return Fail("construct-installation-hardware-disposition-unresolved");

        var compiler = new NativeConstructManufacturingRecipeCompiler(catalog);
        var expectedRetirements = new Dictionary<(string Instance, string Slot), string>();
        foreach (var part in oldParts.Values)
        {
            newParts.TryGetValue(part.InstanceId, out var after);
            if (after is null)
                expectedRetirements.Add((part.InstanceId, "component"), part.DefinitionId);
            if (part.DesignId is { } design && after?.DesignId != design)
                expectedRetirements.Add((part.InstanceId, "design"), design);
            if (part.PowerSourceId is { } power && after?.PowerSourceId != power)
                expectedRetirements.Add((part.InstanceId, "power-source"), power);
            foreach (var enhancement in (part.EnhancementIds ?? []).Distinct(StringComparer.Ordinal)
                .Except(after?.EnhancementIds ?? [], StringComparer.Ordinal))
                expectedRetirements.Add((part.InstanceId, "enhancement:" + enhancement), enhancement);
        }
        var retirements = request.Retirements ?? [];
        var verifiedRetirements = verified.VerifiedRetirements ?? [];
        if (retirements.Count != expectedRetirements.Count ||
            verifiedRetirements.Count != retirements.Count ||
            retirements.Any(r => r is null || !NativeCraftingQuirks.Id(r.InstalledOccurrenceId) ||
                !NativeCraftingQuirks.Id(r.EvidenceId) ||
                !expectedRetirements.TryGetValue((r.InstanceId, r.SlotId), out var definition) ||
                compiler.ReferenceFor(definition) != r.Definition ||
                !verifiedRetirements.Contains(r)) ||
            retirements.Select(r => (r.InstanceId, r.SlotId)).Distinct().Count() != retirements.Count ||
            retirements.Select(r => r.InstalledOccurrenceId).Distinct(StringComparer.Ordinal).Count() != retirements.Count)
            return Fail("construct-installation-retirement-unresolved");

        // A component and every independently authored option are distinct
        // products, even when mounted at the same component instance.
        var expected = new Dictionary<(string Instance, string Slot), (string Definition, string? Variant,
            IReadOnlyDictionary<string, string>? Materials)>();
        foreach (var part in target)
        {
            oldParts.TryGetValue(part.InstanceId, out var before);
            if (before is null)
                expected.Add((part.InstanceId, "component"), (part.DefinitionId, part.ConstructionVariantId, part.Materials));
            if (part.DesignId is { } design && before?.DesignId != design)
                expected.Add((part.InstanceId, "design"), (design, null, null));
            if (part.PowerSourceId is { } power && before?.PowerSourceId != power)
                expected.Add((part.InstanceId, "power-source"), (power, null, null));
            foreach (var enhancement in (part.EnhancementIds ?? []).Distinct(StringComparer.Ordinal)
                .Except(before?.EnhancementIds ?? [], StringComparer.Ordinal))
                expected.Add((part.InstanceId, "enhancement:" + enhancement), (enhancement, null, null));
        }
        if (expected.Count != request.Selections.Count)
            return Fail("construct-installation-option-acquisition-unresolved");
        if (request.Selections.Any(s => s is null || !NativeCraftingQuirks.Id(s.InstanceId) ||
                !NativeCraftingQuirks.Id(s.AcquisitionId) || !NativeCraftingQuirks.Id(s.HoldingId) ||
                !NativeCraftingQuirks.Id(s.ProductId) || !NativeCraftingQuirks.Id(s.SlotId) || s.ItemRevision < 0) ||
            request.Selections.Select(s => (s.InstanceId, s.SlotId)).Distinct().Count() != expected.Count ||
            request.Selections.Select(s => s.AcquisitionId).Distinct(StringComparer.Ordinal).Count() != expected.Count ||
            request.Selections.Select(s => s.HoldingId).Distinct(StringComparer.Ordinal).Count() != expected.Count ||
            request.Selections.Select(s => s.ProductId).Distinct(StringComparer.Ordinal).Count() != expected.Count)
            return Fail("construct-installation-selection-invalid");
        if (verified.Acquisitions.Count != expected.Count || verified.Acquisitions.Any(a => a is null) ||
            verified.Acquisitions.Select(a => a.AcquisitionId).Distinct(StringComparer.Ordinal).Count() != expected.Count)
            return Fail("construct-installation-acquisition-unresolved");

        var acquisitions = verified.Acquisitions.ToDictionary(x => x.AcquisitionId, StringComparer.Ordinal);
        var debits = new List<NativeConstructInstallationDebit>();
        foreach (var selection in request.Selections)
        {
            if (!expected.TryGetValue((selection.InstanceId, selection.SlotId), out var part) ||
                !acquisitions.TryGetValue(selection.AcquisitionId, out var acquisition) ||
                verified.ConsumedAcquisitionIds.Contains(selection.AcquisitionId) ||
                verified.InstalledProductIds.Contains(selection.ProductId) ||
                acquisition.Item is not { } item || item.HoldingId != selection.HoldingId ||
                item.Revision != selection.ItemRevision || item.Product is not { } product ||
                product.ProductId != selection.ProductId || product.Quantity != 1 ||
                product.Kind != NativeCraftingProductKind.Final ||
                acquisition.ComponentId != part.Definition || acquisition.VariantId != part.Variant ||
                !SameSlots(acquisition.MaterialSlots, part.Materials) ||
                !NativeCraftingQuirks.ValidProduct(product) || !NativeCraftingProvenance.Valid(product))
                return Fail("construct-installation-acquisition-unverified");

            string? receiptId = null, acquisitionEvidenceId = null;
            if (acquisition.ExternalEvidence is { } external)
            {
                if (acquisition.Policy is not null || acquisition.CompilationId is not null ||
                    !NativeCraftingQuirks.Id(external.EvidenceId) ||
                    !NativeCraftingQuirks.ValidReference(external.Source) ||
                    external.ProductId != product.ProductId || external.Component != product.Definition ||
                    compiler.ReferenceFor(acquisition.ComponentId) != product.Definition ||
                    !ExternalCompositionMatches(acquisition, external, compiler, product))
                    return Fail("construct-installation-external-acquisition-unverified");
                acquisitionEvidenceId = external.EvidenceId;
            }
            else
            {
                var compiled = compiler.Compile(acquisition.ComponentId, acquisition.VariantId,
                    acquisition.MaterialSlots, acquisition.Policy).Definition;
                if (compiled is null || compiled.Component != product.Definition ||
                    acquisition.CompilationId != NativeConstructManufacturingExecutor.CompilationIdFor(compiled, acquisition.Policy!) ||
                    !CompositionMatches(compiled.Recipe, acquisition.Policy!, product))
                    return Fail("construct-installation-product-mismatch");
                var receipts = (product.ProductionReceipts ?? []).Where(r =>
                    r.Recipe == compiled.Recipe.Reference && r.ProcedureId == "manufacturing" &&
                    r.ProducingProductId == product.ProductId && r.InvocationId == "root").ToArray();
                if (receipts.Length != 1)
                    return Fail("construct-installation-production-receipt-unverified");
                receiptId = receipts[0].ReceiptId;
            }
            debits.Add(new(selection.InstanceId, selection.AcquisitionId, selection.HoldingId,
                selection.ItemRevision, selection.ProductId, receiptId, SlotId: selection.SlotId,
                AcquisitionEvidenceId: acquisitionEvidenceId));
        }

        var modification = new NativeConstructModificationPlanner(catalog).Plan(
            verified.ExistingConstruction, verified.ExistingProfile, request.TargetAssembly,
            request.TargetProposal, request.EventId, request.SourceMigration);
        if (!modification.CanApply)
            return Fail(modification.Issues.FirstOrDefault()?.Code ?? "construct-installation-modification-unresolved");
        if (!modification.AddedInstanceIds.ToHashSet(StringComparer.Ordinal)
                .SetEquals(debits.Where(x => x.SlotId == "component").Select(x => x.InstanceId)))
            return Fail("construct-installation-modification-mismatch");
        if (!modification.RemovedInstanceIds.ToHashSet(StringComparer.Ordinal)
                .SetEquals(retirements.Where(x => x.SlotId == "component").Select(x => x.InstanceId)))
            return Fail("construct-installation-modification-mismatch");
        return new(true, request, verified.EvidenceId, modification, debits.ToArray(), null, retirements.ToArray());
    }

    private static bool SameBaseHardware(NativeConstructComponentInstance a, NativeConstructComponentInstance b) =>
        a.DefinitionId == b.DefinitionId && a.ConstructionVariantId == b.ConstructionVariantId &&
        SameSlots(a.Materials, b.Materials);

    private static bool SameSlots(IReadOnlyDictionary<string, string>? a, IReadOnlyDictionary<string, string>? b) =>
        (a?.Count ?? 0) == (b?.Count ?? 0) &&
        (a is null || a.All(p => b is not null && b.TryGetValue(p.Key, out var value) && value == p.Value));

    private static bool Same<T>(T a, T b) =>
        JsonElement.DeepEquals(JsonSerializer.SerializeToElement(a), JsonSerializer.SerializeToElement(b));

    private static bool CompositionMatches(NativeCraftingRecipe recipe,
        NativeConstructManufacturingPolicy policy, NativeCraftingProduct product)
    {
        IReadOnlyList<NativeCraftingMaterialRequirement> materials;
        if (recipe.Parameters.TryGetValue("materials", out var immediate) &&
            NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingMaterialRequirement[]>(immediate, out var direct))
            materials = direct!;
        else if (recipe.Parameters.TryGetValue("stages", out var staged) &&
            NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeStageDefinition[]>(staged, out var stages))
            materials = stages!.SelectMany(s => s.Materials ?? []).ToArray();
        else return false;
        var expected = materials.Where(m => m.RetainedQuantity > 0)
            .GroupBy(m => m.Default.Definitions!.Single())
            .ToDictionary(g => g.Key, g => g.Sum(m => m.RetainedQuantity));
        return CompositionMatches(expected, policy.RetainedCompositionProperty, product);
    }

    // The quote validates source recipe identity and slot quantities without
    // assuming its required manufacturing/forging procedure was executed.
    // Only the independently authenticated external acquisition authorizes
    // possession; the quote is used solely for the composition comparison.
    private bool ExternalCompositionMatches(NativeConstructAcquiredComponent acquisition,
        NativeConstructExternalAcquisitionEvidence external,
        NativeConstructManufacturingRecipeCompiler compiler, NativeCraftingProduct product)
    {
        var method = new NativeOriginContractValidator(catalog).FindMethod(
            new("rule.creature-origination", "construct-assembly"));
        if (method is null) return false;
        var quote = NativeCraftingResourceQuoter.Evaluate(catalog, method.AuthoredDefinition,
            [new(acquisition.ComponentId, acquisition.MaterialSlots, acquisition.VariantId)]);
        if (quote.Issues.Any(i => i.Code is not
                ("crafting-quote-prices-unresolved" or "crafting-quote-price-invalid" or
                 "crafting-quote-resource-unknown" or "crafting-quote-resource-price-unresolved" or
                 "crafting-quote-price-overflow")) ||
            quote.Presentation?.Recipes is not { Count: 1 } views ||
            views[0].SourceDefinitionId != acquisition.ComponentId)
            return false;
        var expected = new Dictionary<NativeCraftingReference, long>();
        foreach (var input in views[0].Stages.SelectMany(stage => stage.Inputs).Where(x => x.RetainedInProduct))
        {
            if (compiler.ReferenceFor(input.MaterialId) is not { } reference) return false;
            expected[reference] = checked(expected.GetValueOrDefault(reference) + input.Amount);
        }
        return CompositionMatches(expected, external.RetainedCompositionProperty, product);
    }

    private static bool CompositionMatches(IReadOnlyDictionary<NativeCraftingReference, long> expected,
        NativeCraftingReference? propertyDefinition, NativeCraftingProduct product)
    {
        var properties = product.Properties.Where(p => p.PropertyId == "construct-retained-composition").ToArray();
        if (expected.Count == 0) return properties.Length == 0;
        if (properties.Length != 1 || propertyDefinition is null || properties[0].Definition != propertyDefinition ||
            properties[0].Value is not { } value ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingRetainedMaterial[]>(value, out var entries) ||
            entries is null || entries.Length == 0 || entries.Length > 128 ||
            entries.Any(e => e is null || e.Quantity <= 0 || e.Quantity > 1_000_000 ||
                !NativeCraftingQuirks.Id(e.UseId) || !NativeCraftingQuirks.Id(e.MaterialId) ||
                e.ProducerInvocationId is not null || !NativeCraftingQuirks.ValidReference(e.Definition)) ||
            entries.Select(e => e.UseId).Distinct(StringComparer.Ordinal).Count() != entries.Length)
            return false;
        var actual = entries.GroupBy(e => e.Definition).ToDictionary(g => g.Key, g => g.Sum(e => e.Quantity));
        return expected.Count == actual.Count && expected.All(p => actual.GetValueOrDefault(p.Key) == p.Value);
    }
}
