using System.Security.Cryptography;
using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>
/// Native Manufacturing procedure, immediate-production increment.
/// Supports checkless recipes and singular checked production with explicit policy.
/// No inventory, activity or event persistence is performed here.
/// </summary>
public sealed class NativeManufacturingProcedure(
    Func<NativeCraftingScope, NativeManufacturingQuirkConfiguration?>? verifiedQuirkConfiguration = null,
    Func<NativeCraftingScope, NativeCraftingParticipant, IReadOnlyList<NativeCraftingRecipeKnowledgeEvidence>?>? verifiedKnowledge = null,
    Func<NativeCraftingScope, NativeManufacturingMaterialAuthority?>? verifiedMaterialAuthority = null) : INativeCraftingProcedure
{
    /// <summary>Resolve only the applicable authored activity ability using
    /// the same compiled policy as the physical check. A composing procedure
    /// must independently authorize the exact recipe/check and override.
    /// This is not participant qualification or a resolved check.</summary>
    public static string? ResolveAssociatedAbility(RulesCore.Content.NativeCatalogSnapshot catalog,
        NativeCraftingRecipeCheckDefinition check, string? authorizedActivityAbility = null) =>
        NativeManufacturingChecks.ResolveAssociatedAbility(catalog, check, authorizedActivityAbility);

    public const string SelectionKey = "manufacturing-materials";
    public const string PoolSelectionKey = "manufacturing-pools";
    private static IReadOnlySet<string> Keys(params string[] keys) =>
        new HashSet<string>(keys, StringComparer.Ordinal);

    public NativeCraftingProcedureDescriptor Descriptor { get; } = new(
        "manufacturing", NativeCraftingSubsystem.Manufacturing,
        new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate, NativeCraftingExecutionKind.Persistent },
        Keys("competency", "skill-proficiency", "recipe-knowledge", "technique-knowledge",
            "magical-rarity", "tool", "equipment", "facility", "verified-fact"),
        Keys("materials", "products", "checks", "activity-ability", "rarity", "knowledge", "stages",
            "allow-partial-batches", "session-pools", "period-pools", "abandonment", "activity-action", "allow-concurrent-stages", "composed-state", "ordinary-transfers", "quirk-propagation", "pools", "rework", "relic", "check-destinations", "catastrophe-stock"),
        Keys("crafter"), Keys(SelectionKey, PoolSelectionKey, NativeManufacturingRework.TargetKey, NativeManufacturingRelic.HistoryKey, NativeManufacturingRelic.CheckKey, NativeManufacturingChecks.CheckKey, NativeManufacturingChecks.PerformerKey, NativeManufacturingChecks.ModifierKey,
            NativeManufacturingChecks.QuirkKey, NativeManufacturingChecks.SecondaryKey, NativeManufacturingQualifications.FactKey,
            NativeManufacturingActivity.WindowKey, NativeManufacturingActivity.AttendanceKey, NativeManufacturingActivity.AllocationKey, NativeManufacturingActivity.AbandonKey),
        Keys("competency"), Keys(), [new(null, "working"), new(null, "completed"), new("working", "working"), new("working", "completed"), new(null, "failed"), new("working", "failed"), new("working", "abandoned")],
        RequiredParticipantRoles: Keys("crafter"),
        ContributionKeys: Keys("production"),
        InheritableParticipantRoles: Keys("crafter"),
        SupportedRequirementPhases: NativeManufacturingActivity.RequirementPhases,
        CompletionLifecycleStates: Keys("completed", "failed", "abandoned"), AllowsPartialBatchOutputs: true);

    private NativeCraftingRecipeDefinitionPolicy Policy => new(Descriptor, checkMechanics: NativeManufacturingChecks.Schemas,
        propertyMechanics: NativeManufacturingProductDerivations.PropertyMechanics,
        dynamicCreatorPropertyMechanics: NativeManufacturingProductDerivations.CreatorMechanics,
        failureMechanics: NativeManufacturingActivity.FailureMechanics,
        retryMechanics: NativeManufacturingActivity.RetryMechanics, allowQuirkPropagation: true);

    private (NativeCraftingMaterialRequirement[] Materials, NativeCraftingRecipeProductDefinition[] Products,
        NativeCraftingRecipeCheckDefinition[] Checks, string? ActivityAbility,
        NativeCraftingItemRarity? Rarity, NativeCraftingReference[] Knowledge,
        NativeCraftingRecipeStageDefinition[]? Stages, bool PartialBatches, NativeCraftingRecipePoolRequirement[] SessionPools,
        NativeManufacturingPeriodCost[] PeriodPools,
        NativeManufacturingAbandonmentPolicy? Abandonment, bool Abandon, bool ConcurrentStages,
        NativeManufacturingOrdinaryTransferRule[] OrdinaryTransfers, NativeCraftingRecipeQuirkPropagationRule[] QuirkPropagation, NativeCraftingRecipePoolRequirement[] Pools, NativeManufacturingReworkDefinition? Rework, NativeManufacturingRelicDefinition? Relic, NativeManufacturingCheckDestination[] CheckDestinations, NativeManufacturingAbandonmentPolicy? CatastropheStock)?
        Definition(NativeCraftingScope scope)
    {
        if (scope.Recipe is not { Kind: NativeCraftingDefinitionKind.Recipe } recipe ||
            recipe.ProcedureId != Descriptor.Id)
            return null;

        var policy = Policy;
        var resolved = NativeCraftingRecipeParameters.Resolve(scope,
            [policy.MaterialRule("materials"), policy.ProductRule("products"),
                policy.StageRule("stages"), policy.PoolRule("session-pools"), policy.PoolRule("pools"),
                NativeCraftingRecipeDefinitionCodec.Typed<NativeManufacturingReworkDefinition>("rework", JsonValueKind.Object,
                    NativeManufacturingRework.Valid),
                NativeCraftingRecipeDefinitionCodec.Typed<NativeManufacturingRelicDefinition>("relic", JsonValueKind.Object,
                    NativeManufacturingRelic.Valid),
                NativeCraftingRecipeDefinitionCodec.Typed<NativeManufacturingOrdinaryTransferRule[]>("ordinary-transfers", JsonValueKind.Array,
                    NativeManufacturingMaterials.ValidTransfers), policy.QuirkPropagationRule("quirk-propagation"),
                NativeCraftingRecipeDefinitionCodec.Typed<NativeManufacturingComposedState>("composed-state", JsonValueKind.Object,
                    NativeManufacturingActivity.ValidComposedState, allowOverride: true),
                NativeCraftingRecipeDefinitionCodec.Typed<NativeManufacturingAbandonmentPolicy>("abandonment", JsonValueKind.Object,
                    NativeManufacturingActivity.ValidAbandonment),
                NativeCraftingRecipeDefinitionCodec.Typed<NativeManufacturingAbandonmentPolicy>("catastrophe-stock", JsonValueKind.Object,
                    NativeManufacturingActivity.ValidAbandonment),
                new("activity-action", JsonValueKind.String, DefaultValue: JsonSerializer.SerializeToElement("work"),
                    AllowOverride: true, Validate: v => v.GetString() is "work" or "abandon"),
                NativeCraftingRecipeDefinitionCodec.Typed<NativeManufacturingPeriodCost[]>("period-pools", JsonValueKind.Array,
                    costs => NativeManufacturingActivity.ValidPeriodCosts(costs, policy)),
                new("allow-partial-batches", JsonValueKind.True, DefaultValue: JsonSerializer.SerializeToElement(false)),
                new("allow-concurrent-stages", JsonValueKind.True, DefaultValue: JsonSerializer.SerializeToElement(false)),
                policy.CheckRule("checks"),
                NativeCraftingRecipeDefinitionCodec.Typed<NativeManufacturingCheckDestination[]>("check-destinations", JsonValueKind.Array,
                    NativeManufacturingQualityPlan.ValidDestinations),
                new("activity-ability", JsonValueKind.String, AllowOverride: true,
                    Validate: v => NativeManufacturingChecks.Ability(v.GetString())),
                new("rarity", JsonValueKind.String, Validate: v =>
                    NativeCraftingQualification.TryParseRarity(v.GetString(), out _)),
                NativeCraftingRecipeDefinitionCodec.Typed<NativeCraftingReference[]>("knowledge", JsonValueKind.Array,
                    refs => refs.Length <= 128 && refs.All(NativeCraftingQuirks.ValidReference) &&
                        refs.Select(r => r.DefinitionId).Distinct(StringComparer.Ordinal).Count() == refs.Length)]);
        if (!resolved.Resolved) return null;
        NativeCraftingMaterialRequirement[] materials = [];
        NativeCraftingRecipeProductDefinition[] products = [];
        if (resolved.Values.TryGetValue("materials", out var materialValue))
        {
            if (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingMaterialRequirement[]>(materialValue, out var parsed) ||
                parsed is null) return null;
            materials = parsed;
        }
        if (resolved.Values.TryGetValue("products", out var productValue))
        {
            if (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeProductDefinition[]>(productValue, out var parsed) ||
                parsed is null) return null;
            products = parsed;
        }
        NativeCraftingRecipeStageDefinition[]? stages = null;
        if (resolved.Values.TryGetValue("stages", out var stageValue) &&
            (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeStageDefinition[]>(stageValue, out stages) ||
                stages is not { Length: > 0 })) return null;
        NativeCraftingRecipePoolRequirement[] sessionPools = [];
        if (resolved.Values.TryGetValue("session-pools", out var poolValue))
        {
            if (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipePoolRequirement[]>(poolValue, out var parsed) ||
                parsed is null) return null;
            sessionPools = parsed;
        }
        NativeCraftingRecipePoolRequirement[] pools = [];
        if (resolved.Values.TryGetValue("pools", out var immediatePoolValue))
        {
            if (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipePoolRequirement[]>(immediatePoolValue, out var parsed) ||
                parsed is null) return null;
            pools = parsed;
        }
        NativeManufacturingPeriodCost[] periodPools = [];
        if (resolved.Values.TryGetValue("period-pools", out var periodValue))
        {
            if (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingPeriodCost[]>(periodValue, out var parsed) ||
                parsed is null) return null;
            periodPools = parsed;
        }
        NativeManufacturingAbandonmentPolicy? abandonment = null;
        if (resolved.Values.TryGetValue("abandonment", out var abandonmentValue) &&
            (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingAbandonmentPolicy>(abandonmentValue, out abandonment) ||
                abandonment is null)) return null;
        var abandon = resolved.Values["activity-action"].GetString() == "abandon";
        // Abandonment is an authorized activity command, not a recipe default.
        if (abandon && (abandonment is null || scope.Configuration?.TryGetValue("activity-action", out var action) != true ||
                action.ValueKind != JsonValueKind.String || action.GetString() != "abandon")) return null;
        // Only the trusted invoking parent may supply child progress. A root
        // recipe or root configuration cannot masquerade as a child.
        var isChild = scope.Invocation.Id != "root";
        if (recipe.Parameters.ContainsKey("composed-state") ||
            isChild != resolved.Values.ContainsKey("composed-state") && stages is not null ||
            stages is null && resolved.Values.ContainsKey("composed-state") ||
            isChild && (abandonment is not null || abandon))
            return null;
        if (isChild && stages is not null && !NativeManufacturingActivity.TryComposedState(scope, out _))
            return null;
        NativeManufacturingReworkDefinition? rework = null;
        if (resolved.Values.TryGetValue("rework", out var reworkValue) &&
            (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingReworkDefinition>(reworkValue, out rework) ||
                rework is null)) return null;
        if (rework is not null && (isChild || stages is not null || products.Length != 0 ||
            materials.Any(m => m.RetainedQuantity != 0))) return null;
        NativeManufacturingRelicDefinition? relic = null;
        if (resolved.Values.TryGetValue("relic", out var relicValue) &&
            (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingRelicDefinition>(relicValue, out relic) ||
                relic is null)) return null;
        if (relic is not null && (isChild || stages is not null || rework is not null ||
            products.Length != 1 || products[0].Quantity != 1 || products[0].Kind != NativeCraftingProductKind.Final))
            return null;
        NativeManufacturingAbandonmentPolicy? catastropheStock = null;
        if (resolved.Values.TryGetValue("catastrophe-stock", out var catastropheValue) &&
            (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingAbandonmentPolicy>(catastropheValue, out catastropheStock) ||
                catastropheStock is null || isChild || stages is null ||
                !stages.Any(s => s.Checks is { Count: > 0 } && s.Retry is null))) return null;
        if (catastropheStock is not null && catastropheStock.Preserve.Concat(catastropheStock.Destroy).Any(reference =>
            !stages!.Any(s => s.Products?.Any(p => p.Kind == NativeCraftingProductKind.Intermediate &&
                p.Definition == reference) == true))) return null;
        var partialBatches = resolved.Values["allow-partial-batches"].GetBoolean();
        var concurrentStages = resolved.Values["allow-concurrent-stages"].GetBoolean();
        if (stages is null && (!resolved.Values.ContainsKey("materials") || (products.Length == 0 && rework is null) ||
                partialBatches || concurrentStages || sessionPools.Length != 0 || periodPools.Length != 0 || abandonment is not null || abandon ||
                scope.Requirements.Any(r => r.Phase != NativeCraftingRequirementPhase.Initiation)) ||
            stages is not null && (materials.Length != 0 || products.Length != 0 || pools.Length != 0 ||
                !NativeManufacturingActivity.ValidStages(scope, stages, partialBatches, sessionPools, periodPools)))
            return null;

        // Do not silently drop authored mechanics. Intermediate stock is
        // available to a composing parent; an immediate root cannot leave it.
        if (products.Any(p => p.Kind == NativeCraftingProductKind.Recovery ||
                p.RecoverySourceId is not null))
            return null;
        NativeCraftingRecipeCheckDefinition[] checks = [];
        if (resolved.Values.TryGetValue("checks", out var checkValue))
        {
            if (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeCheckDefinition[]>(checkValue,
                out var parsed) || parsed is null) return null;
            checks = parsed;
        }
        NativeManufacturingCheckDestination[] destinations = [];
        if (resolved.Values.TryGetValue("check-destinations", out var mappingValue))
        {
            if (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingCheckDestination[]>(mappingValue, out var parsed) ||
                parsed is null) return null;
            destinations = parsed;
        }
        var activityAbility = resolved.Values.TryGetValue("activity-ability", out var overrideValue)
            ? overrideValue.GetString() : null;
        if (stages is not null && (checks.Length != 0 || destinations.Any(d => !stages.Any(s => s.Id == d.StageId))) ||
            stages is null && destinations.Any(d => d.StageId is not null) ||
            rework is not null && (checks.Length != 1 || checks[0].InputKey != NativeManufacturingChecks.CheckKey || destinations.Length != 0) ||
            stages is null && rework is null && !NativeManufacturingQualityPlan.Valid(checks, products, destinations) ||
            stages is not null && stages.Any(s => !NativeManufacturingQualityPlan.Valid(s.Checks ?? [], s.Products ?? [],
                destinations.Where(d => d.StageId == s.Id).ToArray())) ||
            checks.Length == 0 && activityAbility is not null && (stages is null || !stages.Any(s => s.Checks is { Count: > 0 })))
            return null;
        NativeCraftingItemRarity? rarity = null;
        if (resolved.Values.TryGetValue("rarity", out var rarityValue))
        {
            if (!NativeCraftingQualification.TryParseRarity(rarityValue.GetString(), out var parsed)) return null;
            rarity = parsed;
        }
        // A declared magical rarity must be enforced by an unconditional
        // rarity gate. Alternative competencies remain possible, but a
        // substitution or alternative cannot remove the rarity restriction.
        var rarityGates = scope.Requirements.Where(r => r.Default.MechanicKey == "magical-rarity").ToArray();
        if ((rarity is not null) != (rarityGates.Length > 0) ||
            rarityGates.Any(r => (r.Alternatives?.Values.Any(a => a.MechanicKey != "magical-rarity") == true) ||
                (r.ContextualSubstitutions?.Values.Any(a => a.Replacement.MechanicKey != "magical-rarity") == true)))
            return null;
        if (relic is not null && (checks.Length != 0 || !NativeManufacturingRelic.ValidRecipe(scope, relic, materials, rarity)))
            return null;
        NativeCraftingReference[] knowledge = [];
        if (resolved.Values.TryGetValue("knowledge", out var knowledgeValue))
        {
            if (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingReference[]>(knowledgeValue, out var refs) ||
                refs is null) return null;
            knowledge = refs;
        }
        NativeManufacturingOrdinaryTransferRule[] ordinary = [];
        if (resolved.Values.TryGetValue("ordinary-transfers", out var ordinaryValue))
        {
            if (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingOrdinaryTransferRule[]>(ordinaryValue, out var parsed) ||
                parsed is null) return null;
            ordinary = parsed;
        }
        NativeCraftingRecipeQuirkPropagationRule[] quirkPropagation = [];
        if (resolved.Values.TryGetValue("quirk-propagation", out var quirkValue))
        {
            if (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeQuirkPropagationRule[]>(quirkValue, out var parsed) ||
                parsed is null) return null;
            quirkPropagation = parsed;
        }
        if (stages is null)
        {
            if (!NativeManufacturingProductDerivations.ValidComposition(materials, products, checks.Length != 0) ||
                ordinary.Any(r => r.StageId is not null) ||
                !NativeManufacturingMaterials.ValidRuleTargets(materials, products, ordinary, quirkPropagation) ||
                isChild && products.Any(p => p.Kind != NativeCraftingProductKind.Intermediate)) return null;
        }
        else if (quirkPropagation.Length != 0 || ordinary.Any(r => !stages.Any(s => s.Id == r.StageId)) ||
            stages.Any(s => !NativeManufacturingProductDerivations.ValidComposition(s.Materials ?? [], s.Products ?? [], s.Checks is { Count: > 0 }) ||
                !NativeManufacturingMaterials.ValidRuleTargets(s.Materials ?? [], s.Products ?? [],
                ordinary.Where(r => r.StageId == s.Id).ToArray(), s.QuirkPropagation ?? [])))
            return null;
        return (materials, products, checks, activityAbility, rarity, knowledge, stages, partialBatches, sessionPools, periodPools,
            abandonment, abandon, concurrentStages, ordinary, quirkPropagation, pools, rework, relic, destinations, catastropheStock);
    }

    public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) =>
        Definition(scope) is { } definition ? (definition.Stages is null ? NativeCraftingExecutionKind.Immediate :
            NativeCraftingExecutionKind.Persistent) : null;

    public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) =>
        Definition(scope) is { } definition ? (definition.Stages is null ? [] : definition.Abandon ?
            NativeManufacturingActivity.AbandonmentCheckpoints(scope) : NativeManufacturingActivity.PlanRequirements(scope, Policy, definition.Stages, definition.PartialBatches, definition.SessionPools, definition.PeriodPools, definition.ActivityAbility, definition.ConcurrentStages, definition.CheckDestinations)) : null;

    public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
        NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
        NativeCraftingRequirementOccurrenceContext occurrence)
    {
        if (Definition(scope) is not { } definition) return new(null);
        return requirement.MechanicKey switch
        {
            "skill-proficiency" => NativeCraftingRecipeQualifications.SkillProficiency(scope, requirement, participants),
            "magical-rarity" => NativeManufacturingQualifications.Rarity(scope, requirement, participants, definition.Rarity),
            "recipe-knowledge" when scope.Recipe?.Reference.DefinitionId == requirement.SubjectId =>
                NativeManufacturingQualifications.Knowledge(scope, requirement, participants, scope.Recipe?.Reference, verifiedKnowledge),
            "technique-knowledge" => NativeManufacturingQualifications.Knowledge(scope, requirement, participants,
                definition.Knowledge.SingleOrDefault(r => r.DefinitionId == requirement.SubjectId), verifiedKnowledge),
            "tool" or "equipment" or "facility" or "verified-fact" =>
                NativeManufacturingQualifications.Access(scope, requirement, participants, occurrence),
            _ => new(null) // Ordinary individual competency gates are handled by Foundation.
        };
    }

    public NativeCraftingStep Resolve(NativeCraftingScope scope)
    {
        NativeCraftingStep Fail(string issue, NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved) =>
            new(status, issue, [], [], []);

        if (Definition(scope) is not { } definition || scope.Recipe is not { } recipe)
            return Fail("manufacturing-recipe-unresolved");
        if (definition.Stages is { } stages)
        {
            if (definition.Abandon)
                return NativeManufacturingActivity.Abandon(scope, stages, definition.Abandonment!);
            return NativeManufacturingActivity.Resolve(scope, Policy, stages, definition.PartialBatches, definition.SessionPools, definition.PeriodPools,
                definition.ActivityAbility, verifiedQuirkConfiguration, definition.ConcurrentStages,
                definition.OrdinaryTransfers, verifiedMaterialAuthority?.Invoke(scope), definition.CheckDestinations, definition.CatastropheStock);
        }

        // The authority must verify this operation-bound allocation event,
        // including the exact recipe, invocation and selected material uses.
        // It is not a check roll. Even a checkless operation needs a unique
        // occurrence to distinguish successive legitimate production attempts.
        var binding = new NativeCraftingInputBinding(Context: new(
            MechanicalContext: JsonSerializer.SerializeToElement(new {
                recipe = recipe.Reference, invocation = scope.Invocation.Id, mechanic = SelectionKey
            })));
        var input = scope.GetInput(SelectionKey, "allocation", binding);
        if (input is null)
        {
            if (scope.IsInputOccurrenceCommitted(SelectionKey, "allocation") ||
                scope.InputOccurrences(SelectionKey).Any(i => i.OccurrenceId == "allocation"))
                return Fail("manufacturing-selection-unresolved");
            return new(NativeCraftingPlanStatus.NeedsInput, "manufacturing-material-selection-required", [], [],
                [new(SelectionKey, "material-selection", OccurrenceId: "allocation", Binding: binding)]);
        }
        if (input.Origin != NativeCraftingInputOrigin.VerifiedChoice ||
            string.IsNullOrWhiteSpace(input.EventId) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingMaterialAllocation[]>(input.Value,
                out var allocations) || allocations is null)
            return Fail("manufacturing-selection-invalid");

        // Use IDs are derived from the exclusive authority event and index, not
        // trusted as globally unique names supplied by an interaction.
        if (allocations.Length > 128 || allocations.Any(a => a is null) ||
            allocations.Select(a => a.UseId).Distinct(StringComparer.Ordinal).Count() != allocations.Length ||
            allocations.Any(a => string.IsNullOrWhiteSpace(a.UseId)))
            return Fail("manufacturing-allocation-invalid");
        var normalized = allocations.Select((a, i) => a with {
            UseId = Identity("use", input.EventId!, scope.Invocation.Id, i.ToString(System.Globalization.CultureInfo.InvariantCulture))
        }).ToArray();
        var materialAuthority = verifiedMaterialAuthority?.Invoke(scope);
        var plan = NativeManufacturingMaterials.Plan(scope, definition.Materials, normalized, materialAuthority);
        if (plan.Status != NativeCraftingPlanStatus.Resolved)
            return Fail(plan.Issue ?? "manufacturing-materials-unresolved", plan.Status);

        var poolPlan = new NativeCraftingRecipePoolPlan(NativeCraftingPlanStatus.Resolved, []);
        var costEvent = input.EventId!;
        if (definition.Pools.Length != 0)
        {
            var poolOccurrence = Identity("pools", input.EventId!, scope.Invocation.Id);
            var poolBinding = new NativeCraftingInputBinding(Context: new(MechanicalContext: JsonSerializer.SerializeToElement(new {
                recipe = recipe.Reference, invocation = scope.Invocation.Id, materialEvent = input.EventId,
                pools = definition.Pools
            })));
            var poolInput = scope.GetInput(PoolSelectionKey, poolOccurrence, poolBinding);
            if (poolInput is null)
            {
                if (scope.IsInputOccurrenceCommitted(PoolSelectionKey, poolOccurrence) ||
                    scope.InputOccurrences(PoolSelectionKey).Any(i => i.OccurrenceId == poolOccurrence))
                    return Fail("manufacturing-pool-selection-invalid");
                return new(NativeCraftingPlanStatus.NeedsInput, "manufacturing-pool-selection-required", [], [],
                    [new(PoolSelectionKey, "pool-allocation", OccurrenceId: poolOccurrence, Binding: poolBinding)]);
            }
            if (poolInput.Origin != NativeCraftingInputOrigin.VerifiedChoice ||
                !NativeCraftingQuirks.Id(poolInput.EventId) ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipePoolAllocation[]>(poolInput.Value, out var poolAllocations) ||
                poolAllocations is null || poolAllocations.Length > 128 ||
                poolAllocations.Any(a => a is null || !NativeCraftingQuirks.Id(a.UseId)) ||
                poolAllocations.Select(a => a.UseId).Distinct(StringComparer.Ordinal).Count() != poolAllocations.Length)
                return Fail("manufacturing-pool-selection-invalid");
            costEvent = poolInput.EventId!;
            poolPlan = NativeCraftingRecipePools.Plan(scope, definition.Pools, poolAllocations.Select(a =>
                a with { UseId = Identity("pool", costEvent, scope.Invocation.Id, a.UseId) }).ToArray());
            if (poolPlan.Status != NativeCraftingPlanStatus.Resolved)
                return Fail(poolPlan.Issue ?? "manufacturing-pools-unresolved", poolPlan.Status);
        }
        if (definition.Relic is { } relic)
        {
            var restoration = NativeManufacturingRelic.Resolve(scope, relic, definition.Rarity, plan, normalized,
                poolPlan, input.EventId!, costEvent, materialAuthority);
            if (restoration.Failure is { } failure) return failure;
            if (restoration.Materials is null) return Fail("manufacturing-relic-unresolved");
            plan = restoration.Materials;
        }
        NativeManufacturingRework.Target? reworkTarget = null;
        if (definition.Rework is { } rework)
        {
            var selection = NativeManufacturingRework.Select(scope, rework, plan, input.EventId!, costEvent);
            if (selection.Failure is { } failure) return failure;
            reworkTarget = selection.Value;
            if (reworkTarget is null) return Fail("manufacturing-rework-target-unresolved");
        }
        string Attempt(NativeCraftingRecipeCheckDefinition check) =>
            Identity("attempt", input.EventId!, costEvent, scope.Invocation.Id, check.Id,
                reworkTarget?.EventId ?? "production", reworkTarget?.Item.HoldingId ?? "",
                reworkTarget?.Item.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "");
        if (definition.Rework is { } reworkRule && reworkTarget is not null)
        {
            var check = definition.Checks.Single();
            var attempt = Attempt(check);
            var result = NativeManufacturingChecks.Resolve(scope, Policy, check, attempt, definition.ActivityAbility);
            if (result.Status == NativeCraftingPlanStatus.NeedsInput)
                return new(result.Status, result.Reason, [], [], result.Inputs ?? []);
            if (result.Status != NativeCraftingPlanStatus.Resolved || result.Outcome is null)
                return Fail(result.Reason, result.Status);
            return NativeManufacturingRework.Resolve(scope, reworkRule, reworkTarget, plan, poolPlan,
                result, attempt, materialAuthority, verifiedQuirkConfiguration?.Invoke(scope));
        }
        var qualityPlan = NativeManufacturingQualityPlan.Resolve(scope, Policy, definition.Checks, definition.Products,
            definition.CheckDestinations, Attempt, definition.ActivityAbility);
        if (qualityPlan.Status == NativeCraftingPlanStatus.NeedsInput)
            return new(qualityPlan.Status, qualityPlan.Reason, [], [], qualityPlan.Inputs ?? []);
        if (qualityPlan.Status != NativeCraftingPlanStatus.Resolved) return Fail(qualityPlan.Reason, qualityPlan.Status);
        if (qualityPlan.Catastrophic)
            return new(NativeCraftingPlanStatus.Resolved, "manufacturing-catastrophic-failure",
                plan.Resources, [], [], PoolSpends: poolPlan.Spends, IntermediateUses: plan.IntermediateUses,
                Completion: NativeCraftingCompletionKind.Invocation);
        var products = new List<NativeCraftingProduct>();
        foreach (var authored in definition.Products)
        {
            var product = NativeManufacturingProductDerivations.Build(scope, Policy, authored,
                Identity("product", input.EventId!, scope.Invocation.Id, authored.Id),
                input.EventId!, plan, qualityPlan.SingleOutcome(authored.Id)?.Result.Outcome,
                qualityPlan.SingleOutcome(authored.Id)?.Attempt);
            if (product is null) return Fail("manufacturing-product-unresolved");
            products.Add(product);
        }
        var configuration = qualityPlan.Entries.Count != 0 || definition.QuirkPropagation.Length > 0 ? verifiedQuirkConfiguration?.Invoke(scope) : null;
        var projected = NativeManufacturingMaterials.Apply(scope, plan,
            definition.Products.Select((p, i) => (p.Id, Product: products[i])).ToDictionary(p => p.Id, p => p.Product),
            definition.OrdinaryTransfers, definition.QuirkPropagation, materialAuthority,
            configuration);
        if (projected is null) return Fail("manufacturing-property-disposition-unresolved");
        products = projected.ToList();
        if (qualityPlan.Entries.Count != 0)
        {
            if (NativeManufacturingQualityPlan.Apply(scope, qualityPlan, definition.Products, products, configuration) is { } quality)
                return quality;
            if (!NativeManufacturingMaterials.ValidateAfterQuality(scope, projected, products,
                    definition.OrdinaryTransfers, materialAuthority, configuration))
                return Fail("manufacturing-final-quality-ineligible");
        }
        if (!NativeManufacturingQualityPlan.CompleteProvenance(scope, products))
            return Fail("manufacturing-production-provenance-unresolved");
        return new(NativeCraftingPlanStatus.Resolved, "manufacturing-completed",
            plan.Resources, products, [], PoolSpends: poolPlan.Spends, IntermediateUses: plan.IntermediateUses,
            Completion: NativeCraftingCompletionKind.Invocation);
    }

    private static string Identity(string kind, params string[] parts) =>
        "manufacturing-" + kind + "-" +
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(parts)));
}
