using System.Text.Json;

namespace RulesCore.Mechanics;

public enum NativeForgingFailedMagicDisposition { PreservePhysical, DestroyPhysical }
public sealed record NativeForgingProfile(NativeCraftingReference Manufacturing, NativeCraftingReference Enchanting,
    NativeForgingFailedMagicDisposition? FailedMagic = null);

/// <summary>Immediate singular Forging increment. Child mechanics own qualification,
/// checks, materials and quality; the root owns the authorized composition and award.
/// Timed production remains unresolved rather than silently becoming immediate.</summary>
public sealed class NativeForgingProcedure : INativeCraftingProcedure
{
    private static IReadOnlySet<string> Keys(params string[] keys) => new HashSet<string>(keys, StringComparer.Ordinal);
    public NativeCraftingProcedureDescriptor Descriptor { get; } = new("forging", NativeCraftingSubsystem.Manufacturing,
        new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate },
        Keys(), Keys("profile", "selection"), Keys("crafter"), Keys(), Keys(), Keys("manufacturing", "enchanting"), []);

    private (NativeForgingProfile Profile, NativeEnchantingSelection Selection)? Configuration(NativeCraftingScope scope)
    {
        if (scope.Invocation.Id != "root" || scope.Recipe is not { Kind: NativeCraftingDefinitionKind.Recipe } ||
            scope.Requirements.Count != 0) return null;
        var resolved = NativeCraftingRecipeParameters.Resolve(scope, [
            NativeCraftingRecipeDefinitionCodec.Typed<NativeForgingProfile>("profile", JsonValueKind.Object,
                p => NativeCraftingQuirks.ValidReference(p.Manufacturing) && NativeCraftingQuirks.ValidReference(p.Enchanting) &&
                    (p.FailedMagic is null || Enum.IsDefined(p.FailedMagic.Value)), required: true),
            NativeCraftingRecipeDefinitionCodec.Typed<NativeEnchantingSelection>("selection", JsonValueKind.Object,
                s => s.Materials is { Count: <= 128 } && s.Pools is { Count: <= 128 } &&
                    NativeManufacturingChecks.Ability(s.Ability) && NativeCraftingQuirks.Id(s.CastingContextId) &&
                    s.Target is null && s.ProvisionalTarget is null, required: true, allowOverride: true)
        ]);
        if (!resolved.Resolved ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeForgingProfile>(resolved.Values["profile"], out var profile) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeEnchantingSelection>(resolved.Values["selection"], out var selection) ||
            profile is null || selection is null ||
            scope.GetChildRecipe("manufacturing", profile.Manufacturing) is not { } physical ||
            scope.GetChildRecipe("enchanting", profile.Enchanting) is not { } magical ||
            physical.Kind != NativeCraftingDefinitionKind.Recipe || magical.Kind != NativeCraftingDefinitionKind.Recipe ||
            physical.Parameters.ContainsKey("stages") || physical.Parameters.ContainsKey("rework") ||
            physical.Parameters.ContainsKey("relic") || magical.Parameters.ContainsKey("work") ||
            !magical.Parameters.TryGetValue("profile", out var magicValue) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeEnchantingRecipeProfile>(magicValue, out var magic) ||
            magic is null || magic.Transformation?.Kind != NativeCraftingQuirkTransformation.AuthorizedAddition ||
            magic.Stages is { Count: > 0 } ||
            !physical.Parameters.TryGetValue("products", out var productValue) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeProductDefinition[]>(productValue, out var products) ||
            products is not { Length: 1 } || products[0].Quantity != 1 ||
            products[0].Kind != NativeCraftingProductKind.Intermediate ||
            products[0].Definition != magic.Transformation.TargetDefinition) return null;
        NativeCraftingRecipeCheckDefinition[] checks = [];
        if (physical.Parameters.TryGetValue("checks", out var checksValue) &&
            (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeCheckDefinition[]>(checksValue, out checks) ||
                checks is null)) return null;
        if (checks.Length != 1) return null;
        var activityAbility = physical.Parameters.TryGetValue("activity-ability", out var abilityValue)
            && abilityValue.ValueKind == JsonValueKind.String ? abilityValue.GetString() : null;
        var ability = NativeManufacturingProcedure.ResolveAssociatedAbility(scope.Catalog, checks[0], activityAbility);
        if (ability is null || selection.Ability != ability) return null;
        return (profile, selection);
    }

    public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) =>
        Configuration(scope) is null ? null : NativeCraftingExecutionKind.Immediate;
    public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) =>
        Configuration(scope) is null ? null : [];
    public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
        NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
        NativeCraftingRequirementOccurrenceContext occurrence) => new(null);

    public NativeCraftingStep Resolve(NativeCraftingScope scope)
    {
        NativeCraftingStep Stop(string reason) => new(NativeCraftingPlanStatus.Unresolved, reason, [], [], []);
        if (Configuration(scope) is not { } config) return Stop("forging-configuration-unresolved");
        var physical = scope.Invoke(new("physical", new("manufacturing", config.Profile.Manufacturing)));
        if (physical.Status != NativeCraftingPlanStatus.Resolved) return physical;
        if (physical.Outcome == "manufacturing-catastrophic-failure")
            // No generic rule says the magical side has not already incurred
            // costs. Reject until a combined physical-failure policy is authored.
            return Stop("forging-physical-failure-disposition-unresolved");
        if (physical.Completion != NativeCraftingCompletionKind.Invocation || physical.Products.Count != 1 ||
            scope.Intermediates.Count != 1 || scope.Intermediates[0] is not { InvocationId: "physical" } source ||
            source.Product.ProductId != physical.Products[0].ProductId) return Stop("forging-physical-product-unresolved");
        var selection = config.Selection with {
            ProvisionalTarget = new(source.InvocationId, source.Product.ProductId)
        };
        var magic = scope.Invoke(new("magic", new("enchanting", config.Profile.Enchanting),
            new Dictionary<string, string> { ["spellcasting-capability"] = "forging" },
            new Dictionary<string, JsonElement> { ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(selection) }));
        if (magic.Status != NativeCraftingPlanStatus.Resolved) return magic;
        var operation = scope.OperationId.ToString("N");
        NativeCraftingStep Publish(string outcome) => new(NativeCraftingPlanStatus.Resolved, outcome, [], [], [],
            Completion: NativeCraftingCompletionKind.Invocation,
            IntermediateTransfers: [new(operation + ":forge-publish", source.InvocationId,
                source.Product.ProductId, 1, operation + ":forged-item")]);
        if (magic.Outcome == "catastrophic" && (magic.IntermediateChanges?.Count ?? 0) == 0)
            return config.Profile.FailedMagic switch {
                NativeForgingFailedMagicDisposition.PreservePhysical => Publish("catastrophic-magic-physical-preserved"),
                NativeForgingFailedMagicDisposition.DestroyPhysical => new(NativeCraftingPlanStatus.Resolved,
                    "catastrophic-magic-physical-destroyed", [], [], [],
                    IntermediateUses: [new(operation + ":forge-destroy", source.InvocationId, source.Product.ProductId, 1)],
                    Completion: NativeCraftingCompletionKind.Invocation),
                _ => Stop("forging-magic-failure-disposition-unresolved")
            };
        if (magic.Completion != NativeCraftingCompletionKind.Invocation ||
            magic.IntermediateChanges is not { Count: 1 } || magic.Products.Count != 0 ||
            magic.ItemChanges?.Count > 0 || scope.Intermediates.Count != 1 ||
            scope.Intermediates[0].Product.ProductId != source.Product.ProductId)
            return Stop("forging-transformation-unresolved");
        return Publish("forged");
    }
}
