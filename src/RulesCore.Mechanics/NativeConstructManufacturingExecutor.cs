using System.Security.Cryptography;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Host-verified selection and existing Foundation context. The host
/// independently verifies policy, resources, events and the saved compilation
/// identity for a resumed activity; these are never public request assertions.</summary>
public sealed record NativeConstructManufacturingAuthorization(
    NativeCraftingVerifiedContext Context, string ComponentId, string? VariantId,
    IReadOnlyDictionary<string, string>? MaterialSlots,
    NativeConstructManufacturingPolicy Policy, string? SavedCompilationId = null);

public interface INativeConstructManufacturingAuthority
{
    NativeConstructManufacturingAuthorization? Load(NativeCraftingRequest request);
}

/// <summary>Persist the compilation ID alongside the existing activity, production
/// occurrence and consequences in the same transaction. No independent activity store.</summary>
public sealed record NativeConstructManufacturingExecutionResult(
    NativeCraftingPlan Plan, string? CompilationId = null);

public sealed class NativeConstructManufacturingExecutor(NativeCatalogSnapshot catalog)
{
    internal const string IntermediateProvenance = "construct-activity-intermediate";

    public NativeConstructManufacturingExecutionResult Resolve(
        NativeCraftingRequest request, INativeConstructManufacturingAuthority authority)
    {
        NativeConstructManufacturingExecutionResult Stop(string reason) =>
            new(new(7, request, null, NativeCraftingPlanStatus.Unresolved, reason, [], [], [], []));
        var authorization = authority.Load(request);
        if (authorization is null || authorization.Context is null)
            return Stop("construct-production-authorization-unresolved");
        var compiled = new NativeConstructManufacturingRecipeCompiler(catalog).Compile(
            authorization.ComponentId, authorization.VariantId, authorization.MaterialSlots, authorization.Policy);
        if (compiled.Definition is not { } definition)
            return Stop(compiled.Issue ?? "construct-production-definition-unresolved");
        if (request.Selection.Definition != definition.Recipe.Reference)
            return Stop("construct-production-reference-mismatch");
        var id = CompilationIdFor(definition, authorization.Policy);
        if (authorization.Context.Activity is not null
                ? authorization.SavedCompilationId != id
                : authorization.SavedCompilationId is not null)
            return Stop("construct-production-compilation-mismatch");

        var procedure = new NativeManufacturingProcedure(verifiedMaterialAuthority: scope =>
            new(Facts: allocation => IntermediateFacts(scope, allocation)));
        var plan = new NativeCraftingFramework(catalog,
            new ExactAuthority(authorization.Context, definition.Recipe), [procedure]).Resolve(request);
        return new(plan, plan.Status == NativeCraftingPlanStatus.Resolved ? id : null);
    }

    internal static string CompilationIdFor(NativeConstructManufacturingDefinition definition,
        NativeConstructManufacturingPolicy policy) =>
        "construct-compilation-" + Convert.ToHexString(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(new {
                definition.Recipe, definition.Component, definition.ConstructionVariantId,
                slots = definition.MaterialSlots.OrderBy(x => x.Key, StringComparer.Ordinal).ToArray(),
                Policy = policy
            })));

    private static NativeCraftingMaterialFacts? IntermediateFacts(NativeCraftingScope scope,
        NativeCraftingMaterialAllocation allocation)
    {
        // Definition identity alone is insufficient. Only the current root's
        // verified activity stock from its exact prior Manufacturing recipe
        // can establish this provenance. External holdings never qualify.
        if (scope.Invocation.Id != "root" || allocation.ProducerInvocationId != "root" ||
            scope.Context.Activity is not { } activity || scope.Recipe is not { } recipe ||
            activity.Definition != recipe.Reference)
            return null;
        var stock = scope.Intermediates.SingleOrDefault(i => i.InvocationId == "root" &&
            i.Product.ProductId == allocation.MaterialId && i.Definition == recipe.Reference &&
            i.ProcedureId == "manufacturing");
        if (stock is null || stock.Product.Kind != NativeCraftingProductKind.Intermediate ||
            !NativeCraftingProvenance.Valid(stock.Product)) return null;
        var receipt = (stock.Product.ProductionReceipts ?? []).SingleOrDefault(r =>
            r.ProcedureId == "manufacturing" && r.InvocationId == "root" &&
            r.Recipe == recipe.Reference && r.ProducingProductId == stock.Product.ProductId);
        return receipt is null ? null : new(allocation.MaterialId, "root", stock.Product.Definition,
            receipt.ReceiptId, ProvenanceIds: [IntermediateProvenance]);
    }

    private sealed class ExactAuthority(NativeCraftingVerifiedContext context, NativeCraftingRecipe recipe)
        : INativeCraftingAuthority
    {
        public NativeCraftingVerifiedContext? Load(NativeCraftingRequest request) => context;
        public NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext verified,
            NativeCraftingReference reference) => recipe.Reference == reference ? recipe : null;
    }
}
