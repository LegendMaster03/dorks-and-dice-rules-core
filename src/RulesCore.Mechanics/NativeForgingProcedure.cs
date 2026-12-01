using System.Text.Json;
using System.Text.Json.Serialization;

namespace RulesCore.Mechanics;

public enum NativeForgingFailedMagicDisposition { PreservePhysical, DestroyPhysical }
public sealed record NativeForgingProfile(NativeCraftingReference Manufacturing, NativeCraftingReference Enchanting,
    NativeForgingFailedMagicDisposition? FailedMagic = null,
    NativeForgingFailedMagicDisposition? Abandonment = null,
    bool CommitPhysicalFailureWithoutMagic = false);
public sealed record NativeForgingOperation(string Action, NativeEnchantingWorkOperation? MagicWork = null);
public sealed record NativeForgingProgress(string Ability, string CastingContextId,
    NativeManufacturingComposedState? PhysicalChild, string? PhysicalProductId,
    [property: JsonPropertyName(NativeEnchantingProcedure.EnchantingChildrenKey)]
    IReadOnlyDictionary<string, NativeEnchantingChildState> EnchantingChildren);

/// <summary>Singular native Forging. Children own checks, qualification, resource
/// costs and quality; this root owns composition, progress and publication.
/// A single timed child may be composed with an immediate child. Concurrent
/// timed/timed scheduling requires its own verified cross-child work policy.</summary>
public sealed class NativeForgingProcedure : INativeCraftingProcedure
{
    private const string Physical = "physical";
    private const string Magic = "magic";
    private const string Abandon = "forging-abandonment";
    private const int SchemaVersion = 1;
    private static IReadOnlySet<string> Keys(params string[] keys) => new HashSet<string>(keys, StringComparer.Ordinal);
    public NativeCraftingProcedureDescriptor Descriptor { get; } = new("forging", NativeCraftingSubsystem.Manufacturing,
        new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate, NativeCraftingExecutionKind.Persistent },
        Keys(), Keys("profile", "selection", "work"), Keys("crafter"), Keys(Abandon), Keys(), Keys("manufacturing", "enchanting"),
        [new(null, "working"), new(null, "failed"), new("working", "working"),
            new("working", "completed"), new("working", "failed"), new("working", "abandoned")],
        CompletionLifecycleStates: Keys("completed", "failed", "abandoned"));

    private sealed record Config(NativeForgingProfile Profile, NativeEnchantingSelection Selection,
        NativeCraftingReference Product, bool PhysicalTimed, bool MagicTimed, NativeForgingOperation? Work)
    {
        public bool Persistent => PhysicalTimed || MagicTimed;
    }

    private Config? Configuration(NativeCraftingScope scope)
    {
        if (scope.Invocation.Id != "root" || scope.Recipe is not { Kind: NativeCraftingDefinitionKind.Recipe } recipe ||
            scope.Requirements.Count != 0 || recipe.Parameters.ContainsKey("work")) return null;
        var resolved = NativeCraftingRecipeParameters.Resolve(scope, [
            NativeCraftingRecipeDefinitionCodec.Typed<NativeForgingProfile>("profile", JsonValueKind.Object,
                p => NativeCraftingQuirks.ValidReference(p.Manufacturing) && NativeCraftingQuirks.ValidReference(p.Enchanting) &&
                    (p.FailedMagic is null || Enum.IsDefined(p.FailedMagic.Value)) &&
                    (p.Abandonment is null || Enum.IsDefined(p.Abandonment.Value)), required: true),
            NativeCraftingRecipeDefinitionCodec.Typed<NativeEnchantingSelection>("selection", JsonValueKind.Object,
                s => s.Materials is { Count: <= 128 } && s.Pools is { Count: <= 128 } &&
                    NativeManufacturingChecks.Ability(s.Ability) && NativeCraftingQuirks.Id(s.CastingContextId) &&
                    s.Target is null && s.ProvisionalTarget is null, required: true, allowOverride: true),
            NativeCraftingRecipeDefinitionCodec.Typed<NativeForgingOperation>("work", JsonValueKind.Object,
                w => (w.Action == "advance" && w.MagicWork?.Abandon != true) ||
                    (w.Action == "abandon" && w.MagicWork is null), allowOverride: true)
        ]);
        if (!resolved.Resolved ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeForgingProfile>(resolved.Values["profile"], out var profile) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeEnchantingSelection>(resolved.Values["selection"], out var selection) ||
            profile is null || selection is null ||
            scope.GetChildRecipe("manufacturing", profile.Manufacturing) is not { } physical ||
            scope.GetChildRecipe("enchanting", profile.Enchanting) is not { } magical ||
            physical.Kind != NativeCraftingDefinitionKind.Recipe || magical.Kind != NativeCraftingDefinitionKind.Recipe ||
            physical.Parameters.ContainsKey("rework") || physical.Parameters.ContainsKey("relic") ||
            magical.Parameters.ContainsKey("work") ||
            !magical.Parameters.TryGetValue("profile", out var magicValue) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeEnchantingRecipeProfile>(magicValue, out var magic) ||
            magic is null || magic.Transformation?.Kind != NativeCraftingQuirkTransformation.AuthorizedAddition ||
            magic.Transformation.ReplaceOrdinaryProperties is not null ||
            magic.Transformation.CatastrophicDestroysTarget || magic.AllowAbandonment) return null;
        var physicalTimed = physical.Parameters.TryGetValue("stages", out var stagesValue);
        var magicTimed = magic.Stages is { Count: > 0 };
        if (physicalTimed && magicTimed) return null;
        IReadOnlyList<NativeCraftingRecipeProductDefinition>? products;
        IReadOnlyList<NativeCraftingRecipeCheckDefinition>? checks;
        if (physicalTimed)
        {
            // This increment supports a single checked physical stage, not a
            // root guessing which of several stage checks governs its magic.
            if (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeStageDefinition[]>(stagesValue, out var stages) ||
                stages is not { Length: 1 } || stages[0] is null ||
                stages[0].Work is null || stages[0].Dependencies is not { Count: 0 }) return null;
            products = stages[0].Products;
            checks = stages[0].Checks;
        }
        else
        {
            if (!physical.Parameters.TryGetValue("products", out var productValue) ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeProductDefinition[]>(productValue, out var parsedProducts) ||
                !physical.Parameters.TryGetValue("checks", out var checksValue) ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeCheckDefinition[]>(checksValue, out var parsedChecks)) return null;
            products = parsedProducts;
            checks = parsedChecks;
        }
        if (products is not { Count: 1 } || products[0] is null || products[0].Quantity != 1 ||
            products[0].Kind != NativeCraftingProductKind.Intermediate ||
            products[0].Definition != magic.Transformation.TargetDefinition ||
            checks is not { Count: 1 } || checks[0] is null) return null;
        var activityAbility = physical.Parameters.TryGetValue("activity-ability", out var abilityValue)
            && abilityValue.ValueKind == JsonValueKind.String ? abilityValue.GetString() : null;
        var ability = NativeManufacturingProcedure.ResolveAssociatedAbility(scope.Catalog, checks[0], activityAbility);
        if (ability is null || selection.Ability != ability) return null;
        NativeForgingOperation? op = null;
        if (resolved.Values.TryGetValue("work", out var workValue) &&
            !NativeCraftingRecipeDefinitionCodec.TryRead(workValue, out op)) return null;
        var persistent = physicalTimed || magicTimed;
        if ((!persistent && (op is not null || profile.Abandonment is not null)) ||
            (op?.MagicWork is not null && !magicTimed) ||
            (op?.Action == "abandon" && (profile.Abandonment is null || scope.Context.Activity is null))) return null;
        return new(profile, selection, products[0].Definition, physicalTimed, magicTimed, op);
    }

    public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) =>
        Configuration(scope) is { } c ? c.Persistent ? NativeCraftingExecutionKind.Persistent :
            NativeCraftingExecutionKind.Immediate : null;
    public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) =>
        Configuration(scope) is null ? null : [];
    public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
        NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
        NativeCraftingRequirementOccurrenceContext occurrence) => new(null);

    private static NativeForgingProgress? ReadProgress(NativeCraftingScope scope, Config config)
    {
        var prior = scope.Context.Activity;
        if (prior is null)
            return scope.Intermediates.Count == 0
                ? new(config.Selection.Ability, config.Selection.CastingContextId, null, null,
                    new Dictionary<string, NativeEnchantingChildState>()) : null;
        if (!config.Persistent || prior.Lifecycle != "working" || prior.SchemaVersion != SchemaVersion ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeForgingProgress>(prior.Progress, out var saved) ||
            saved is null || saved.Ability != config.Selection.Ability ||
            saved.CastingContextId != config.Selection.CastingContextId ||
            saved.EnchantingChildren is null || saved.EnchantingChildren.Count > 1 ||
            (saved.PhysicalChild is { } physical &&
                (!config.PhysicalTimed || !NativeManufacturingActivity.ValidComposedState(physical) ||
                physical.ActivityId != scope.Context.ActivityId || physical.InvocationId != Physical ||
                physical.Recipe != config.Profile.Manufacturing || physical.Fingerprint != scope.Context.Fingerprint ||
                physical.RootRevision > prior.Revision)) ||
            config.PhysicalTimed != (saved.PhysicalChild is not null)) return null;
        if (saved.PhysicalProductId is null)
        {
            if (scope.Intermediates.Count != 0 || saved.EnchantingChildren.Count != 0 ||
                saved.PhysicalChild is not { Lifecycle: "working" } child ||
                child.RootRevision != prior.Revision) return null;
        }
        else if (scope.Intermediates.Count != 1 ||
            !MatchesSource(scope.Intermediates[0], config, saved.PhysicalProductId) ||
            (config.PhysicalTimed && saved.PhysicalChild?.Lifecycle != "completed") ||
            saved.EnchantingChildren.Any(p => !config.MagicTimed || p.Key != Magic ||
                p.Value is null || p.Value.Closed || p.Value.Recipe != config.Profile.Enchanting ||
                p.Value.InvocationId != Magic)) return null;
        return saved;
    }

    private static bool MatchesSource(NativeCraftingIntermediate source, Config config, string id) =>
        source.InvocationId == Physical && source.ProcedureId == "manufacturing" &&
        source.Definition == config.Profile.Manufacturing && source.Product.ProductId == id &&
        source.Product.Definition == config.Product && source.Product.Quantity == 1 &&
        source.Product.Kind == NativeCraftingProductKind.Intermediate &&
        NativeCraftingQuirks.ValidProduct(source.Product) && NativeCraftingProvenance.Valid(source.Product);

    public NativeCraftingStep Resolve(NativeCraftingScope scope)
    {
        NativeCraftingStep Stop(string reason) => new(NativeCraftingPlanStatus.Unresolved, reason, [], [], []);
        if (Configuration(scope) is not { } config || ReadProgress(scope, config) is not { } state)
            return Stop("forging-configuration-or-progress-unresolved");
        var operation = scope.OperationId.ToString("N");
        NativeCraftingStep Finish(string outcome, string lifecycle, NativeForgingProgress final,
            IReadOnlyList<NativeCraftingIntermediateTransfer>? transfers = null,
            IReadOnlyList<NativeCraftingIntermediateUse>? uses = null) =>
            new(NativeCraftingPlanStatus.Resolved, outcome, [], [], [],
                ActivityUpdate: config.Persistent ? new(lifecycle, SchemaVersion,
                    NativeCraftingRecipeDefinitionCodec.Encode(final)) : null,
                IntermediateUses: uses,
                Completion: config.Persistent ? NativeCraftingCompletionKind.Activity : NativeCraftingCompletionKind.Invocation,
                IntermediateTransfers: transfers);
        NativeCraftingStep Working(string outcome, NativeForgingProgress progress) =>
            new(NativeCraftingPlanStatus.Resolved, outcome, [], [], [],
                ActivityUpdate: new("working", SchemaVersion, NativeCraftingRecipeDefinitionCodec.Encode(progress)),
                Completion: NativeCraftingCompletionKind.Operation);
        NativeCraftingStep DisposePhysical(NativeForgingFailedMagicDisposition policy, string outcome,
            string lifecycle, NativeForgingProgress final, NativeCraftingIntermediate stock) =>
            policy == NativeForgingFailedMagicDisposition.PreservePhysical
                ? Finish(outcome + "-physical-preserved", lifecycle, final,
                    [new(operation + ":forge-publish", stock.InvocationId, stock.Product.ProductId, 1, operation + ":forged-item")])
                : Finish(outcome + "-physical-destroyed", lifecycle, final, uses:
                    [new(operation + ":forge-destroy", stock.InvocationId, stock.Product.ProductId, 1)]);

        if (config.Work?.Action == "abandon")
        {
            var binding = new NativeCraftingInputBinding(Context: new(MechanicalContext:
                JsonSerializer.SerializeToElement(new { recipe = scope.Recipe!.Reference,
                    activity = scope.Context.ActivityId, revision = scope.Context.Activity!.Revision,
                    operation = scope.OperationId, state, stock = scope.Intermediates, policy = config.Profile.Abandonment })));
            var occurrence = operation + ":abandon";
            var evidence = scope.GetInput(Abandon, occurrence, binding);
            if (evidence is null)
                return scope.InputOccurrences(Abandon).Any(i => i.OccurrenceId == occurrence) ||
                    scope.IsInputOccurrenceCommitted(Abandon, occurrence)
                    ? Stop("forging-abandonment-evidence-invalid")
                    : new(NativeCraftingPlanStatus.NeedsInput, "forging-abandonment-confirmation-required", [], [],
                        [new(Abandon, "abandonment-confirmation", OccurrenceId: occurrence, Binding: binding)]);
            if (evidence.Origin != NativeCraftingInputOrigin.VerifiedChoice || evidence.Value.ValueKind != JsonValueKind.True)
                return Stop("forging-abandonment-unverified");
            return state.PhysicalProductId is null
                ? Finish("forging-abandoned", "abandoned", state)
                : DisposePhysical(config.Profile.Abandonment!.Value, "forging-abandoned", "abandoned", state,
                    scope.Intermediates[0]);
        }

        if (state.PhysicalProductId is null)
        {
            if (config.Work?.MagicWork is not null) return Stop("forging-magic-work-before-physical-product");
            IReadOnlyDictionary<string, JsonElement>? parameters = null;
            if (config.PhysicalTimed)
            {
                if (scope.Context.ActivityId is not { } activity) return Stop("forging-activity-required");
                var childState = state.PhysicalChild ?? NativeManufacturingComposedState.Begin(
                    activity, Physical, config.Profile.Manufacturing, scope.Context.Fingerprint);
                parameters = new Dictionary<string, JsonElement> {
                    ["composed-state"] = NativeCraftingRecipeDefinitionCodec.Encode(childState)
                };
            }
            var physical = scope.Invoke(new(Physical, new("manufacturing", config.Profile.Manufacturing), Parameters: parameters));
            if (physical.Status != NativeCraftingPlanStatus.Resolved) return physical;
            if (config.PhysicalTimed)
            {
                if (physical.ComposedProgress is not { } childProgress ||
                    !NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingComposedState>(childProgress, out var next) ||
                    next is null || next.InvocationId != Physical || next.Recipe != config.Profile.Manufacturing ||
                    next.RootRevision != (scope.Context.Activity?.Revision ?? -1) + 1)
                    return Stop("forging-physical-progress-unresolved");
                state = state with { PhysicalChild = next };
                if (next.Lifecycle == "working" && scope.Intermediates.Count == 0 && physical.Products.Count == 0)
                    return Working(physical.Outcome, state);
                if (next.Lifecycle != "completed" && next.Lifecycle != "failed")
                    return Stop("forging-physical-progress-unresolved");
            }
            if (physical.Outcome == "manufacturing-catastrophic-failure")
                return config.Profile.CommitPhysicalFailureWithoutMagic && scope.Intermediates.Count == 0 &&
                    physical.Products.Count == 0
                    ? Finish("catastrophic-physical", "failed", state)
                    : Stop("forging-physical-failure-disposition-unresolved");
            if (physical.Completion != NativeCraftingCompletionKind.Invocation || physical.Products.Count != 1 ||
                scope.Intermediates.Count != 1 ||
                !MatchesSource(scope.Intermediates[0], config, physical.Products[0].ProductId))
                return Stop("forging-physical-product-unresolved");
            state = state with { PhysicalProductId = physical.Products[0].ProductId };
            if (config.Persistent) return Working("forging-physical-completed", state);
        }
        if (scope.Intermediates.Count != 1 ||
            !MatchesSource(scope.Intermediates[0], config, state.PhysicalProductId))
            return Stop("forging-physical-product-unresolved");
        var source = scope.Intermediates[0];
        var selection = config.Selection with {
            ProvisionalTarget = new(source.InvocationId, source.Product.ProductId)
        };
        var magicParameters = new Dictionary<string, JsonElement> {
            ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(selection)
        };
        if (config.MagicTimed)
        {
            if (config.Work?.MagicWork is not { } work) return Stop("forging-magic-work-required");
            magicParameters["work"] = NativeCraftingRecipeDefinitionCodec.Encode(work);
        }
        var magic = scope.Invoke(new(Magic, new("enchanting", config.Profile.Enchanting),
            new Dictionary<string, string> { ["spellcasting-capability"] = "forging" }, magicParameters));
        if (magic.Status != NativeCraftingPlanStatus.Resolved) return magic;
        if (config.MagicTimed)
        {
            if (magic.ComposedProgress is not { } childProgress ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeEnchantingChildState>(childProgress, out var child) ||
                child is null || child.InvocationId != Magic || child.Recipe != config.Profile.Enchanting)
                return Stop("forging-magic-progress-unresolved");
            state = state with { EnchantingChildren = new Dictionary<string, NativeEnchantingChildState> { [Magic] = child } };
            if (!child.Closed)
                return magic.Completion is NativeCraftingCompletionKind.Operation or NativeCraftingCompletionKind.Stage &&
                    magic.IntermediateChanges?.Count is null or 0 && magic.Products.Count == 0 &&
                    scope.Intermediates.Count == 1 && MatchesSource(scope.Intermediates[0], config, source.Product.ProductId)
                    ? Working(magic.Outcome, state) : Stop("forging-magic-progress-unresolved");
        }
        if (magic.Outcome == "catastrophic" && (magic.IntermediateChanges?.Count ?? 0) == 0)
            return config.Profile.FailedMagic is { } disposition
                ? DisposePhysical(disposition, "catastrophic-magic", "failed", state, source)
                : Stop("forging-magic-failure-disposition-unresolved");
        if (magic.Completion != NativeCraftingCompletionKind.Invocation ||
            magic.IntermediateChanges is not { Count: 1 } || magic.Products.Count != 0 ||
            magic.ItemChanges?.Count > 0 || scope.Intermediates.Count != 1 ||
            !MatchesSource(scope.Intermediates[0], config, source.Product.ProductId))
            return Stop("forging-transformation-unresolved");
        return Finish("forged", "completed", state,
            [new(operation + ":forge-publish", source.InvocationId, source.Product.ProductId, 1, operation + ":forged-item")]);
    }
}
