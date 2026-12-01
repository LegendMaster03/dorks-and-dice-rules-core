using System.Text.Json;

namespace RulesCore.Mechanics;

public sealed record NativeEnchantingCheckProfile(string SkillId, int Dc,
    IReadOnlyList<string> AllowedAbilities);
/// <summary>An additional explicitly authored pass gate, not a second
/// graduated outcome or a contributor to the final check's margin.</summary>
public sealed record NativeEnchantingPassCheck(string Id, NativeEnchantingCheckProfile Check);
public sealed record NativeEnchantingRecipeProfile(
    NativeCraftingRecipeProductDefinition Product,
    IReadOnlyList<NativeCraftingMaterialRequirement> Materials,
    IReadOnlyList<NativeCraftingRecipePoolRequirement> Pools,
    string? EssenceRequirementId, int MinimumPotency, int MaximumPotency,
    IReadOnlyList<NativeCraftingReference> Essences,
    NativeEnchantingCheckProfile? Check, bool Checkless,
    string QuirkPool, IReadOnlyList<NativeCraftingReference> EligibleQuirks,
    bool CatastrophicConsumesInputs = false,
    NativeEnchantingTransformationProfile? Transformation = null,
    NativeCraftingReference? CreatorSpell = null,
    NativeCraftingQuirkSelectionMode QuirkSelectionMode = NativeCraftingQuirkSelectionMode.WeightedEvent,
    IReadOnlyList<NativeEnchantingStage>? Stages = null,
    IReadOnlyList<NativeEnchantingPassCheck>? FinalPassChecks = null,
    bool AllowAbandonment = false,
    IReadOnlyList<string>? ConsumeQualityMaterials = null);
public sealed record NativeEnchantingTransformationProfile(
    NativeCraftingQuirkTransformation Kind, NativeCraftingReference TargetDefinition,
    IReadOnlyList<NativeCraftingReference>? ReplaceOrdinaryProperties = null,
    bool CatastrophicDestroysTarget = false);
public sealed record NativeEnchantingTarget(string HoldingId, long Revision,
    IReadOnlyList<string> ReplaceOccurrences, string? AllowanceReceiptId = null,
    IReadOnlyList<string>? ReplacePropertyIds = null);
// A timed Forging child may pin the exact planned producer recipe while
// the physical object is still being manufactured. Terminal production
// always requires the actual product ID in addition to the producer pin.
public sealed record NativeEnchantingIntermediateTarget(string ProducerInvocationId, string? ProductId,
    NativeCraftingReference? PlannedProducerRecipe = null);
public sealed record NativeEnchantingCreatorSpellValues(int SaveDc, int AttackModifier);
public sealed record NativeEnchantingSelection(
    IReadOnlyList<NativeCraftingMaterialAllocation> Materials,
    IReadOnlyList<NativeCraftingRecipePoolAllocation> Pools,
    string Ability, string CastingContextId, NativeEnchantingTarget? Target = null,
    NativeEnchantingIntermediateTarget? ProvisionalTarget = null);
public sealed record NativeEnchantingRoll(NativeRollMode Mode, int First,
    int? Second = null, int AdditionalModifier = 0);

/// <summary>Compiled Enchanting handler. Register through Foundation with a trusted
/// exact-revision quirk rule set. Unsupported transformations and property
/// derivations remain unresolved.</summary>
public sealed partial class NativeEnchantingProcedure : INativeCraftingProcedure
{
    private const string ProcedureId = "enchanting";
    private const string Role = "crafter";
    private const string Capability = "spellcasting-capability";
    private const string ForgingCapability = "forging-capability";
    private const string Knowledge = "recipe-knowledge";
    private const string Fact = "qualification-fact";
    private const string Check = "enchanting-check";
    private const string Creator = "creator-spell-values";
    private const string TargetAuthorization = "enchanting-target";
    private const string PriorAllowance = "prior-allowance";
    private const string SaveDc = "creator-spell-save-dc";
    private const string AttackModifier = "creator-spell-attack-modifier";
    private const string MaterialProperty = "material-property";
    private const string MaterialDerivation = "enchanting-material-derivation";
    private const string MaterialDisposition = "enchanting-material-disposition";
    private readonly IReadOnlyList<NativeCraftingQuirkRule> _rules;
    public NativeEnchantingProcedure(IReadOnlyList<NativeCraftingQuirkRule> rules) =>
        _rules = Array.AsReadOnly(rules.ToArray());

    public NativeCraftingProcedureDescriptor Descriptor { get; } = new(
        ProcedureId, NativeCraftingSubsystem.Enchanting,
        new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate, NativeCraftingExecutionKind.Persistent },
        new HashSet<string> { Capability, ForgingCapability, Knowledge, "skill-proficiency", "verified-capability" },
        new HashSet<string> { "profile", "selection", "work" },
        new HashSet<string> { Role, WorkerRole }, new HashSet<string> { Fact, Check, Creator, TargetAuthorization, PriorAllowance, "quirk-roll", "secondary", Window, Attendance, WorkerQualification, MaterialFacts, MaterialApplicability, MaterialDerivation, MaterialDisposition, QuirkConditions, Abandonment },
        new HashSet<string> { Capability }, new HashSet<string>(),
        [new(null, "working"), new("working", "working"), new("working", "closed"), new("working", "abandoned")],
        RequiredParticipantRoles: new HashSet<string> { Role },
        MandatoryRequirements: [
            new(Capability, new(Capability, Capability, Role, MaximumParticipants: 1),
                ContextualSubstitutions: new Dictionary<string, NativeCraftingContextualSubstitution> {
                    ["forging"] = new("forging", new(ForgingCapability, ForgingCapability, Role, MaximumParticipants: 1))
                }),
            new(Knowledge, new(Knowledge, Knowledge, Role, MaximumParticipants: 1))
        ],
        InheritableParticipantRoles: new HashSet<string> { Role },
        SupportedRequirementPhases: new[] { Capability, Knowledge, ForgingCapability, "skill-proficiency", "verified-capability" }
            .ToDictionary(k => k, _ => (IReadOnlySet<NativeCraftingRequirementPhase>)new HashSet<NativeCraftingRequirementPhase> {
                NativeCraftingRequirementPhase.Execution, NativeCraftingRequirementPhase.Stage, NativeCraftingRequirementPhase.Completion }),
        CompletionLifecycleStates: new HashSet<string> { "closed", "abandoned" });

    private static bool Id(string? id) => NativeCraftingQuirks.Id(id);
    private static bool Ability(string? id) => id is "strength" or "dexterity" or "constitution" or
        "intelligence" or "wisdom" or "charisma";
    private NativeCraftingRecipeDefinitionPolicy ProductPolicy() => new(Descriptor,
        propertyMechanics: new Dictionary<string, IReadOnlyList<NativeCraftingParameterRule>> {
            [SaveDc] = [], [AttackModifier] = [],
            [MaterialProperty] = [new("useId", JsonValueKind.String, Required: true, Validate: v => Id(v.GetString())),
                new("propertyId", JsonValueKind.String, Required: true, Validate: v => Id(v.GetString()))]
        });

    private static bool ValidCheck(NativeEnchantingCheckProfile? check) =>
        check is not null && Id(check.SkillId) && check.Dc >= 0 &&
        check.AllowedAbilities is { Count: > 0 and <= 6 } &&
        check.AllowedAbilities.All(Ability) &&
        check.AllowedAbilities.Distinct(StringComparer.Ordinal).Count() == check.AllowedAbilities.Count;

    private static bool ValidPassChecks(IReadOnlyList<NativeEnchantingPassCheck>? checks) =>
        checks is null || checks.Count <= 32 &&
        checks.All(c => c is not null && Id(c.Id) && c.Id.Length <= 64 && ValidCheck(c.Check)) &&
        checks.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() == checks.Count;

    private bool ValidProfile(NativeEnchantingRecipeProfile p)
    {
        var policy = ProductPolicy();
        return p.Product is not null && policy.ValidateProducts([p.Product]) &&
            p.Product.Kind is NativeCraftingProductKind.Final or NativeCraftingProductKind.Intermediate &&
            p.Product.Quantity == 1 &&
            (p.CreatorSpell is null ? !(p.Product.Properties ?? []).Any(prop => prop.Derivation.Key != MaterialProperty) :
                NativeCraftingQuirks.ValidReference(p.CreatorSpell) &&
                (p.Product.Properties ?? []).Any(prop => prop.Derivation.Key != MaterialProperty)) &&
            Enum.IsDefined(p.QuirkSelectionMode) &&
            (p.Transformation is null ||
                Enum.IsDefined(p.Transformation.Kind) &&
                NativeCraftingQuirks.ValidReference(p.Transformation.TargetDefinition) &&
                p.Product.Definition == p.Transformation.TargetDefinition &&
                p.Product.Kind == NativeCraftingProductKind.Final &&
                (!p.Transformation.CatastrophicDestroysTarget || p.CatastrophicConsumesInputs) &&
                (p.Transformation.ReplaceOrdinaryProperties is null ||
                    p.Transformation.ReplaceOrdinaryProperties is { Count: > 0 and <= 128 } replacements &&
                    replacements.All(NativeCraftingQuirks.ValidReference) &&
                    replacements.Distinct().Count() == replacements.Count &&
                    p.Product.Properties is { Count: > 0 })) &&
            NativeCraftingRecipeMaterials.ValidateRequirements(p.Materials) && policy.ValidatePools(p.Pools) &&
            (p.ConsumeQualityMaterials is null || p.ConsumeQualityMaterials is { Count: > 0 and <= 128 } quality &&
                quality.All(id => Id(id) && id != p.EssenceRequirementId &&
                    p.Materials.Count(m => m.Id == id && !m.Reusable && m.RetainedQuantity == 0) == 1) &&
                quality.Distinct(StringComparer.Ordinal).Count() == quality.Count) &&
            p.MinimumPotency >= 0 && p.MaximumPotency <= 5 && p.MinimumPotency <= p.MaximumPotency &&
            p.Essences is not null && p.Essences.Count <= 128 &&
            p.Essences.All(NativeCraftingQuirks.ValidReference) && p.Essences.Distinct().Count() == p.Essences.Count &&
            (p.EssenceRequirementId is null ? p.MinimumPotency == 0 && p.Essences.Count == 0 :
                p.Essences.Count > 0 && p.Materials.Count(m => m.Id == p.EssenceRequirementId && !m.Reusable && m.RetainedQuantity == 0) == 1) &&
            p.Checkless == (p.Check is null) &&
            (p.Check is null || ValidCheck(p.Check)) &&
            ValidPassChecks(p.FinalPassChecks) &&
            Id(p.QuirkPool) && p.EligibleQuirks is not null && p.EligibleQuirks.Count <= 128 &&
            p.EligibleQuirks.All(NativeCraftingQuirks.ValidReference) &&
            p.EligibleQuirks.Distinct().Count() == p.EligibleQuirks.Count && ValidStages(p.Stages) &&
            (!p.AllowAbandonment || p.Stages is { Count: > 0 });
    }
    private (NativeEnchantingRecipeProfile Profile, NativeEnchantingSelection Selection, NativeEnchantingWorkOperation? Work)? Configuration(NativeCraftingScope scope)
    {
        if (scope.Recipe is null || scope.Recipe.ProcedureId != ProcedureId) return null;
        var schema = new[] {
            NativeCraftingRecipeDefinitionCodec.Typed<NativeEnchantingRecipeProfile>("profile", JsonValueKind.Object, ValidProfile, required: true),
            NativeCraftingRecipeDefinitionCodec.Typed<NativeEnchantingSelection>("selection", JsonValueKind.Object,
                s => s.Materials is { Count: <= 128 } && s.Pools is { Count: <= 128 } &&
                    Ability(s.Ability) && Id(s.CastingContextId), required: true, allowOverride: true),
            NativeCraftingRecipeDefinitionCodec.Typed<NativeEnchantingWorkOperation>("work", JsonValueKind.Object,
                ValidWorkOperation, allowOverride: true)
        };
        var resolved = NativeCraftingRecipeParameters.Resolve(scope, schema);
        if (!resolved.Resolved ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeEnchantingRecipeProfile>(resolved.Values["profile"], out var profile) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeEnchantingSelection>(resolved.Values["selection"], out var selection) ||
            profile is null || selection is null ||
            (profile.Transformation is null) != (selection.Target is null && selection.ProvisionalTarget is null) ||
            (selection.ProvisionalTarget is { } provisional && (selection.Target is not null ||
                scope.Invocation.Id == "root" || scope.Invocation.Substitutions?.GetValueOrDefault(Capability) != "forging" ||
                scope.Configuration?.ContainsKey("selection") != true ||
                !Id(provisional.ProducerInvocationId) ||
                (provisional.ProductId is not null && !Id(provisional.ProductId)) ||
                (provisional.PlannedProducerRecipe is null && !Id(provisional.ProductId)) ||
                (provisional.PlannedProducerRecipe is { } producer &&
                    !NativeCraftingQuirks.ValidReference(producer)) ||
                profile.Transformation?.Kind != NativeCraftingQuirkTransformation.AuthorizedAddition ||
                profile.Transformation.ReplaceOrdinaryProperties is not null ||
                profile.Transformation.CatastrophicDestroysTarget)) ||
            (selection.Target is { } t && (!Id(t.HoldingId) || t.Revision < 0 ||
                t.ReplaceOccurrences is null || t.ReplaceOccurrences.Count > 128 ||
                t.ReplaceOccurrences.Any(id => !Id(id)) ||
                t.ReplaceOccurrences.Distinct(StringComparer.Ordinal).Count() != t.ReplaceOccurrences.Count ||
                (t.AllowanceReceiptId is not null && !Id(t.AllowanceReceiptId)) ||
                (t.ReplacePropertyIds is { } ids && (ids.Count > 128 || ids.Any(id => !Id(id)) ||
                    ids.Distinct(StringComparer.Ordinal).Count() != ids.Count)) ||
                (t.ReplacePropertyIds?.Count ?? 0) != (profile.Transformation?.ReplaceOrdinaryProperties?.Count ?? 0))) ||
            (profile.Check is not null && !profile.Check.AllowedAbilities.Contains(selection.Ability))) return null;
        NativeEnchantingWorkOperation? work = null;
        if (resolved.Values.TryGetValue("work", out var value) &&
            !NativeCraftingRecipeDefinitionCodec.TryRead(value, out work)) return null;
        if ((profile.Stages is { Count: > 0 }) != (work is not null)) return null;
        if (selection.ProvisionalTarget is { } provisionalTarget &&
            ((provisionalTarget.PlannedProducerRecipe is not null && work is null) ||
             (provisionalTarget.ProductId is null && work?.StageId is null))) return null;
        if (work?.Abandon == true && (!profile.AllowAbandonment || scope.Invocation.Id != "root" ||
            scope.Context.Activity is not { Lifecycle: "working" } ||
            scope.Configuration?.ContainsKey("work") != true)) return null;
        if (profile.Stages?.Any(s => s.Check is { } check && !check.AllowedAbilities.Contains(selection.Ability)) == true ||
            profile.FinalPassChecks?.Any(c => !c.Check.AllowedAbilities.Contains(selection.Ability)) == true) return null;
        return (profile, selection, work);
    }

    public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope)
    {
        if (Configuration(scope) is not { } config || !SupportedCheckpoints(scope, config.Profile))
            return null;
        // Child creation must be provisional stock; a child transformation
        // is staged by Foundation. No direct final award from a child.
        if (scope.Invocation.Id != "root" && config.Profile.Transformation is null &&
            config.Profile.Product.Kind != NativeCraftingProductKind.Intermediate) return null;
        return config.Work is null ? NativeCraftingExecutionKind.Immediate :
            scope.Context.ActivityId is not null ? NativeCraftingExecutionKind.Persistent : null;
    }

    public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope)
    {
        if (Configuration(scope) is not { } config || !SupportedCheckpoints(scope, config.Profile))
            return null;
        if (config.Work is null)
            return Checkpoints(scope, "immediate", null, false, NativeCraftingCompletionKind.Invocation);
        var progress = ReadProgress(scope, config.Profile, config.Selection);
        if (progress is null || !ValidNext(scope, config.Profile, config.Work, progress)) return null;
        var boundary = NativeCraftingCompletionKind.Operation;
        if (config.Work.StageId is null) boundary = TerminalBoundary(scope);
        else
        {
            var stage = config.Profile.Stages!.Single(s => s.Id == config.Work.StageId);
            var work = Work(scope, stage, config.Work, progress, true);
            if (work.Status == NativeCraftingPlanStatus.Unresolved) return null;
            if (work.Work?.TargetsMet == true &&
                !(stage.FailedCheckDisposition == NativeEnchantingFailedCheckDisposition.ConsumePeriodCostsAndRestartStage &&
                    InspectFailedPass(scope, stage, config.Work, config.Selection)))
                boundary = NativeCraftingCompletionKind.Stage;
        }
        return Checkpoints(scope, config.Work.PeriodId, config.Work.StageId,
            boundary == NativeCraftingCompletionKind.Stage, boundary);
    }

    public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
        NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
        NativeCraftingRequirementOccurrenceContext occurrence)
    {
        if (requirement.MechanicKey == "skill-proficiency")
            return NativeCraftingRecipeQualifications.SkillProficiency(scope, requirement, participants);
        if (Configuration(scope) is not { } config || participants.Count != 1 ||
            requirement.MinimumRanks != 0 || requirement.RequiresProficiency ||
            requirement.MechanicKey is not (Capability or ForgingCapability or Knowledge or "verified-capability"))
            return new(null);
        if (requirement.MechanicKey == ForgingCapability &&
            (!scope.Invocation.Substitutions?.ContainsKey(Capability) ?? true)) return new(null);
        var actor = participants[0];
        var context = JsonSerializer.SerializeToElement(new { recipe = scope.Recipe!.Reference,
            requirement.MechanicKey, requirement.SubjectId, actor.StateRevision,
            config.Selection.Ability, config.Selection.CastingContextId });
        return NativeCraftingRecipeQualifications.VerifiedFact(requirement, participants, occurrence,
            Fact, occurrence.RequirementId + ":" + occurrence.OccurrenceId, context, actor.CharacterId);
    }

    public NativeCraftingStep Resolve(NativeCraftingScope scope)
    {
        if (Configuration(scope) is not { } config || !SupportedCheckpoints(scope, config.Profile))
            return Stop("enchanting-configuration-unresolved");
        if (config.Work is not null) return ResolveWork(scope, config.Profile, config.Selection, config.Work);
        var failure = EvaluateDue(scope, Checkpoints(scope, "immediate", null, false, NativeCraftingCompletionKind.Invocation));
        return failure ?? ResolveProduction(scope);
    }

    private NativeCraftingStep ResolveProduction(NativeCraftingScope scope)
    {
        NativeCraftingStep Fail(string reason, NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved) =>
            new(status, reason, [], [], []);
        if (Configuration(scope) is not { } config ||
            scope.ParticipantsForRole(Role) is not { Count: 1 } actors)
            return Fail("enchanting-configuration-unresolved");
        var p = config.Profile; var selection = config.Selection; var actor = actors[0];
        NativeCraftingExistingItem? target = null;
        NativeCraftingIntermediate? provisionalTarget = null;
        var replacedProperties = new HashSet<string>(StringComparer.Ordinal);
        if (selection.Target is { } selected)
        {
            target = scope.Context.ExistingItems.SingleOrDefault(i => i.HoldingId == selected.HoldingId);
            if (target is null || target.Revision != selected.Revision ||
                target.Product.Definition != p.Transformation!.TargetDefinition ||
                target.Product.Quantity != 1 || target.Product.Kind != NativeCraftingProductKind.Final ||
                !NativeCraftingQuirks.ValidProduct(target.Product) || !NativeCraftingProvenance.Valid(target.Product))
                return Fail("enchanting-target-unresolved");
            if (selected.ReplacePropertyIds is { Count: > 0 } ids)
            {
                replacedProperties.UnionWith(ids);
                var selectedProperties = target.Product.Properties.Where(prop => replacedProperties.Contains(prop.PropertyId)).ToArray();
                if (selectedProperties.Length != replacedProperties.Count ||
                    !selectedProperties.Select(prop => prop.Definition).ToHashSet().SetEquals(p.Transformation.ReplaceOrdinaryProperties!) ||
                    selectedProperties.Any(prop => target.Product.Quirks.Any(q => q.OccurrenceId == prop.SourceOccurrenceId ||
                        q.Properties.Any(qp => qp.PropertyId == prop.PropertyId))) ||
                    selected.AllowanceReceiptId is null)
                    return Fail("enchanting-ordinary-replacement-unresolved");
            }
            var binding = new NativeCraftingInputBinding(Role, actor.CharacterId, Context: new(
                MechanicalContext: JsonSerializer.SerializeToElement(new {
                    recipe = scope.Recipe!.Reference, actor.StateRevision, target.HoldingId,
                    target.Revision, target.Product.ProductId, transformation = p.Transformation, selection.Target,
                    properties = p.Product.Properties, existingProperties = target.Product.Properties,
                    existingQuirks = target.Product.Quirks.Select(q => new { q.OccurrenceId, q.Definition, q.OriginKind }).ToArray(),
                    operation = scope.OperationId
                })));
            var evidence = scope.GetInput(TargetAuthorization, "target", binding);
            if (evidence is null)
                return scope.InputOccurrences(TargetAuthorization).Any(i => i.OccurrenceId == "target") ||
                    scope.IsInputOccurrenceCommitted(TargetAuthorization, "target")
                    ? Fail("enchanting-target-authorization-invalid")
                    : new(NativeCraftingPlanStatus.NeedsInput, "enchanting-target-authorization-required", [], [],
                        [new(TargetAuthorization, "qualification-fact", OccurrenceId: "target", Binding: binding)]);
            if (evidence.Origin != NativeCraftingInputOrigin.VerifiedEvent ||
                evidence.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return Fail("enchanting-target-authorization-invalid");
            if (!evidence.Value.GetBoolean()) return Fail("enchanting-target-ineligible", NativeCraftingPlanStatus.Ineligible);
            if (p.Transformation.Kind == NativeCraftingQuirkTransformation.Replace &&
                selected.AllowanceReceiptId is null)
                return Fail("enchanting-durable-allowance-required");
        }
        if (selection.ProvisionalTarget is { } selectedIntermediate)
        {
            provisionalTarget = scope.Intermediates.SingleOrDefault(i =>
                i.InvocationId == selectedIntermediate.ProducerInvocationId &&
                i.Product.ProductId == selectedIntermediate.ProductId);
            if (provisionalTarget is null || provisionalTarget.ProcedureId != "manufacturing" ||
                (selectedIntermediate.PlannedProducerRecipe is { } producer &&
                    provisionalTarget.Definition != producer) ||
                provisionalTarget.Product.Definition != p.Transformation!.TargetDefinition ||
                provisionalTarget.Product.Quantity != 1 ||
                provisionalTarget.Product.Kind != NativeCraftingProductKind.Intermediate ||
                !NativeCraftingQuirks.ValidProduct(provisionalTarget.Product) ||
                !NativeCraftingProvenance.Valid(provisionalTarget.Product) ||
                provisionalTarget.Product.Quirks.Any(q => q.OriginKind == ProcedureId) ||
                (provisionalTarget.Product.ApplicableAllowanceReceiptIds ?? []).Any(id =>
                    NativeCraftingProvenance.ApplicableAllowance(provisionalTarget.Product, id, ProcedureId) is not null))
                return Fail("enchanting-provisional-target-unresolved");
            var binding = new NativeCraftingInputBinding(Role, actor.CharacterId, Context: new(
                MechanicalContext: JsonSerializer.SerializeToElement(new {
                    recipe = scope.Recipe!.Reference, actor.StateRevision, provisionalTarget,
                    transformation = p.Transformation, selection, properties = p.Product.Properties,
                    operation = scope.OperationId
                })));
            var evidence = scope.GetInput(TargetAuthorization, "target", binding);
            if (evidence is null)
                return scope.InputOccurrences(TargetAuthorization).Any(i => i.OccurrenceId == "target") ||
                    scope.IsInputOccurrenceCommitted(TargetAuthorization, "target")
                    ? Fail("enchanting-target-authorization-invalid")
                    : new(NativeCraftingPlanStatus.NeedsInput, "enchanting-target-authorization-required", [], [],
                        [new(TargetAuthorization, "qualification-fact", OccurrenceId: "target", Binding: binding)]);
            if (evidence.Origin != NativeCraftingInputOrigin.VerifiedEvent ||
                evidence.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return Fail("enchanting-target-authorization-invalid");
            if (!evidence.Value.GetBoolean()) return Fail("enchanting-target-ineligible", NativeCraftingPlanStatus.Ineligible);
        }
        var materials = PlanMaterials(scope, p.Materials, selection.Materials, "production", out var materialInteraction);
        if (materialInteraction is not null) return materialInteraction;
        if (materials.Status != NativeCraftingPlanStatus.Resolved)
            return Fail(materials.Issue ?? "enchanting-materials-unresolved", materials.Status);
        if (target is not null && materials.Materials.Any(m =>
            m.Allocation.ProducerInvocationId is null && m.Allocation.MaterialId == target.HoldingId))
            return Fail("enchanting-target-must-not-be-material");
        if (provisionalTarget is not null && materials.Materials.Any(m =>
            m.Allocation.ProducerInvocationId == provisionalTarget.InvocationId &&
            m.Allocation.MaterialId == provisionalTarget.Product.ProductId))
            return Fail("enchanting-target-must-not-be-material");
        var pools = NativeCraftingRecipePools.Plan(scope, p.Pools, selection.Pools);
        if (pools.Status != NativeCraftingPlanStatus.Resolved)
            return Fail(pools.Issue ?? "enchanting-pools-unresolved", pools.Status);
        // Consuming an ordinary manufactured component is distinct from
        // transferring an existing item's magical/physical quality or allowance.
        var disposition = ResolveMaterialHistoryDisposition(scope, materials, "production",
            p.ConsumeQualityMaterials);
        if (disposition is not null) return disposition;
        var essence = materials.Materials.Where(m => m.Allocation.RequirementId == p.EssenceRequirementId).ToArray();
        if (p.EssenceRequirementId is not null &&
            (essence.Length != 1 || essence[0].Allocation.ProducerInvocationId is not null ||
             essence[0].Allocation.RetainedQuantity != 0))
            return Fail("enchanting-essence-allocation-unresolved");
        if (materials.Materials.Any(m => m.Allocation.RequirementId != p.EssenceRequirementId &&
            NativeCraftingEssenceIdentity.NativePotency(scope.Catalog, m.Definition) is not null))
            return Fail("enchanting-extra-essence-unresolved");
        var potency = NativeEnchantingEssence.Evaluate(scope, p.Essences.ToHashSet(),
            essence.Length == 1 ? essence[0].Allocation.MaterialId : null,
            essence.Length == 1 ? essence[0].Allocation.Quantity : 0,
            p.MinimumPotency, p.MaximumPotency, NativeEnchantingEssence.ProvisionalAllowance);
        if (potency is null) return Fail("enchanting-potency-unresolved");
        if (!potency.Eligible) return Fail("enchanting-potency-ineligible", NativeCraftingPlanStatus.Ineligible);
        foreach (var gate in p.FinalPassChecks ?? [])
        {
            var pass = gate.Check;
            var result = ResolvePassCheck(scope, pass, "final-pass-" + gate.Id, new {
                recipe = scope.Recipe!.Reference, actor.StateRevision, selection, operation = scope.OperationId,
                gate.Id, pass.SkillId, pass.Dc, phase = "final-pass"
            }, selection);
            if (result is not null) return result;
        }
        var outcome = NativeCraftingOutcomes.Checkless();
        if (p.Check is { } check)
        {
            var definition = new NativeCraftingRecipeCheckDefinition("enchanting", Check, Role, new("enchanting-skill"));
            var context = JsonSerializer.SerializeToElement(new { recipe = scope.Recipe!.Reference,
                actor.StateRevision, check.SkillId, check.Dc, selection, operation = scope.OperationId });
            var input = NativeCraftingRecipeChecks.Claim(scope, definition, "enchanting", actor.CharacterId, context);
            if (input is null)
            {
                var required = NativeCraftingRecipeChecks.Request(scope, definition, "enchanting", actor.CharacterId, context);
                return required is null || scope.InputOccurrences(Check).Any(i => i.OccurrenceId == "enchanting") ||
                    scope.IsInputOccurrenceCommitted(Check, "enchanting")
                    ? Fail("enchanting-check-evidence-invalid")
                    : new(NativeCraftingPlanStatus.NeedsInput, "enchanting-check-required", [], [], [required]);
            }
            if (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeEnchantingRoll>(input.Value, out var roll) || roll is null)
                return Fail("enchanting-roll-unresolved");
            var total = NativeEnchantingChecks.Total(scope.Catalog, actor, check.SkillId, selection.Ability,
                roll.Mode, roll.First, roll.Second, roll.AdditionalModifier);
            if (total is null) return Fail("enchanting-skill-check-unresolved");
            outcome = NativeCraftingOutcomes.Resolve(total.Value, check.Dc, NativeCraftingOutcomes.ProvisionalManufacturing)!;
        }
        if (outcome.Catastrophic && materials.Materials.Any(m => !m.Reusable && m.Product is { } source &&
            source.Properties.Any(prop => !source.Quirks.Any(q => q.OccurrenceId == prop.SourceOccurrenceId))))
            return Fail("enchanting-catastrophic-property-disposition-unresolved");
        if (outcome.Catastrophic && target is null)
            // The verified provisional target exists only in authorized
            // Forging composition. Its ordinary catastrophic disposition
            // consumes the actual authorized magical inputs; the Forging
            // root owns disposition of the physical intermediate.
            // Standalone Enchanting retains its explicit policy.
            return p.CatastrophicConsumesInputs || provisionalTarget is not null
                ? new(NativeCraftingPlanStatus.Resolved, "catastrophic", materials.Resources, [], [],
                    PoolSpends: pools.Spends, IntermediateUses: materials.IntermediateUses,
                    Completion: NativeCraftingCompletionKind.Invocation)
                : Fail("enchanting-catastrophe-consequence-unresolved");
        // Capture independently established values for the exact spell,
        // performer revision and selected casting context.
        NativeEnchantingCreatorSpellValues? creatorValues = null;
        if (!outcome.Catastrophic && p.CreatorSpell is { } spell)
        {
            var binding = new NativeCraftingInputBinding(Role, actor.CharacterId, Context: new(
                MechanicalContext: JsonSerializer.SerializeToElement(new {
                    recipe = scope.Recipe!.Reference, spell, actor.StateRevision,
                    selection.Ability, selection.CastingContextId, operation = scope.OperationId
                })));
            var evidence = scope.GetInput(Creator, "creator", binding);
            if (evidence is null)
                return scope.InputOccurrences(Creator).Any(i => i.OccurrenceId == "creator") ||
                    scope.IsInputOccurrenceCommitted(Creator, "creator")
                    ? Fail("enchanting-creator-evidence-invalid")
                    : new(NativeCraftingPlanStatus.NeedsInput, "enchanting-creator-evidence-required", [], [],
                        [new(Creator, "creator-spell-values", OccurrenceId: "creator", Binding: binding)]);
            if (evidence.Origin != NativeCraftingInputOrigin.VerifiedEvent ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeEnchantingCreatorSpellValues>(evidence.Value, out creatorValues) ||
                creatorValues is null || creatorValues.SaveDc < 0 || creatorValues.SaveDc > 1000000 ||
                creatorValues.AttackModifier is < -1000000 or > 1000000)
                return Fail("enchanting-creator-evidence-invalid");
        }
        // A catastrophic rework validates history and explicit destruction;
        // it never derives or awards a replacement property.
        var product = ProductPolicy().BuildProduct(p.Product with {
            Properties = outcome.Catastrophic ? [] : (p.Product.Properties ?? [])
                .Where(prop => prop.Derivation.Key != MaterialProperty).ToArray()
        },
            scope.OperationId.ToString("N") + ":" + scope.Invocation.Id + ":" + p.Product.Id,
            (authored, parameters) => NativeCraftingRecipeCreatorProperties.Create(scope, authored, Role,
                actor.CharacterId, creator => creatorValues is null ? null : authored.Derivation.Key switch {
                    SaveDc => JsonSerializer.SerializeToElement(creatorValues.SaveDc),
                    AttackModifier => JsonSerializer.SerializeToElement(creatorValues.AttackModifier),
                    _ => null
                }));
        if (product is null) return Fail("enchanting-product-unresolved");
        // Evaluate derivation against the actual retained target plus authored
        // additions, not a detached recipe-only product.
        var replaceOccurrences = selection.Target?.ReplaceOccurrences.ToHashSet(StringComparer.Ordinal) ??
            new HashSet<string>(StringComparer.Ordinal);
        var originalTarget = target?.Product ?? provisionalTarget?.Product;
        var projectedDestination = originalTarget is null ? product : originalTarget with {
            Properties = [.. originalTarget.Properties.Where(prop => !replacedProperties.Contains(prop.PropertyId) &&
                !replaceOccurrences.Contains(prop.SourceOccurrenceId)), .. product.Properties],
            Quirks = originalTarget.Quirks.Where(quirk => !replaceOccurrences.Contains(quirk.OccurrenceId)).ToArray()
        };
        var derived = Array.Empty<NativeCraftingProperty>();
        if (!outcome.Catastrophic)
        {
            var derivationInteraction = ResolveMaterialDerivations(scope, actor, p.Product, materials,
                projectedDestination, out derived);
            if (derivationInteraction is not null) return derivationInteraction;
            product = product with { Properties = [.. product.Properties, .. derived] };
        }
        var quirkPolicy = new NativeCraftingQuirkPolicy(NativeEnchantingEssence.ProvisionalPolicyId,
            ProcedureId, p.QuirkPool, 128, potency.TotalBoonAllowance,
            SelectionMode: p.QuirkSelectionMode, RequiresPotencyEvidence: true);
        if (provisionalTarget is not null)
        {
            var before = provisionalTarget.Product;
            if (product.Properties.Any(prop => before.Properties.Concat(before.Quirks.SelectMany(q => q.Properties))
                .Any(old => old.PropertyId == prop.PropertyId ||
                    (old.Definition.SourceId == prop.Definition.SourceId &&
                     old.Definition.DefinitionId == prop.Definition.DefinitionId))))
                return Fail("enchanting-property-accumulation-unresolved");
            product = before with { Properties = [.. before.Properties, .. product.Properties] };
        }
        var conditionInteraction = ResolveQuirkConditions(scope, p, selection, target, product, outcome, out var conditions);
        if (conditionInteraction is not null) return conditionInteraction;
        if (target is not null && selection.Target is { } change)
        {
            // Exact replacement is distinct from accumulation. The target
            // authorization must independently certify each selected ordinary
            // property is magical and replaceable, not an inherent material
            // property. No quirk effect can be detached from its occurrence.
            if (product.Properties.Any(prop => target.Product.Properties.Where(old => !replacedProperties.Contains(old.PropertyId))
                .Concat(target.Product.Quirks.SelectMany(q => q.Properties))
                .Any(old => old.PropertyId == prop.PropertyId ||
                    (old.Definition.SourceId == prop.Definition.SourceId &&
                     old.Definition.DefinitionId == prop.Definition.DefinitionId))))
                return Fail("enchanting-property-accumulation-unresolved");
            if (change.AllowanceReceiptId is null && target.Product.Quirks.Any(q => q.OriginKind == ProcedureId))
                return Fail("enchanting-durable-allowance-required");
            // A recipe that does not require fresh essence can still rework
            // under the original historical potency, rather than a zero cap.
            NativeCraftingPotencyResult? fresh = potency;
            if (change.AllowanceReceiptId is { } allowanceId && p.EssenceRequirementId is null)
            {
                var historical = NativeCraftingProvenance.ApplicableAllowance(target.Product, allowanceId, ProcedureId);
                if (historical?.Potency is not { } originalPotency ||
                    originalPotency.Potency < p.MinimumPotency || originalPotency.Potency > p.MaximumPotency)
                    return Fail("enchanting-historical-potency-unresolved");
                quirkPolicy = quirkPolicy with { TotalBoonAllowance = historical.EffectiveBoonAllowance };
                fresh = null;
            }
            // Shared reworking applies the independently authorized ordinary
            // changes before quirk selection and checks the complete result.
            var result = NativeCraftingQuirkReworking.Resolve(scope, change.HoldingId, change.Revision,
                scope.OperationId.ToString("N") + ":" + scope.Invocation.Id + ":change",
                p.Transformation!.Kind, change.ReplaceOccurrences.ToHashSet(StringComparer.Ordinal),
                outcome, quirkPolicy, _rules, "enchanting", "quirk-roll", "secondary",
                p.EligibleQuirks.ToHashSet(), conditions: conditions, performer: new(Role, actor.CharacterId),
                potency: fresh, priorAllowanceInputKey: PriorAllowance,
                priorAllowanceReceiptId: change.AllowanceReceiptId, requireDurableHistory: true,
                replaceOrdinaryPropertyIds: outcome.Catastrophic ? null : replacedProperties,
                addOrdinaryProperties: outcome.Catastrophic ? null : product.Properties);
            if (result.Status == NativeCraftingPlanStatus.Resolved && result.Catastrophic)
            {
                // Child destruction requires a composing root disposition;
                // an ordinary child material debit must not destroy a target
                // before the parent has authorized terminal publication.
                if (!p.CatastrophicConsumesInputs || !p.Transformation.CatastrophicDestroysTarget ||
                    scope.Invocation.Id != "root" ||
                    !scope.Context.Holdings.TryGetValue(change.HoldingId, out var holding) ||
                    holding.Definition != target.Product.Definition || holding.AvailableQuantity != 1 ||
                    scope.RemainingHoldingQuantity(change.HoldingId) != 1)
                    return Fail("enchanting-target-destruction-unresolved");
                return new(NativeCraftingPlanStatus.Resolved, "catastrophic",
                    [.. materials.Resources, new(scope.OperationId.ToString("N") + ":destroy-target", change.HoldingId, 1)],
                    [], [], PoolSpends: pools.Spends, IntermediateUses: materials.IntermediateUses,
                    Completion: NativeCraftingCompletionKind.Invocation);
            }
            if (result.Status != NativeCraftingPlanStatus.Resolved || result.ItemChange is null)
                return new(result.Status == NativeCraftingPlanStatus.Resolved ? NativeCraftingPlanStatus.Unresolved :
                    result.Status, result.Reason, [], [], result.RequiredInputs);
            var changed = result.ItemChange.Result;
            var destinationInteraction = ValidateDerivedDestinations(scope, actor, changed, derived);
            if (destinationInteraction is not null) return destinationInteraction;
            if (!NativeCraftingQuirks.ValidProduct(changed) || !NativeCraftingProvenance.Valid(changed))
                return Fail("enchanting-target-result-unresolved");
            return new(NativeCraftingPlanStatus.Resolved, result.Reason, materials.Resources, [], [],
                PoolSpends: pools.Spends, IntermediateUses: materials.IntermediateUses,
                ItemChanges: [result.ItemChange with { Result = changed }],
                Completion: NativeCraftingCompletionKind.Invocation);
        }
        var quirks = NativeCraftingQuirks.Resolve(scope, product, outcome, quirkPolicy, _rules,
            "enchanting", "quirk-roll", "secondary", p.EligibleQuirks.ToHashSet(), conditions: conditions, performer: new(Role, actor.CharacterId), potency: potency);
        if (quirks.Status != NativeCraftingPlanStatus.Resolved || quirks.Product is null)
            return new(quirks.Status, quirks.Reason, [], [], quirks.RequiredInputs);
        var finalDestinationInteraction = ValidateDerivedDestinations(scope, actor, quirks.Product, derived);
        if (finalDestinationInteraction is not null) return finalDestinationInteraction;
        if (provisionalTarget is not null)
        {
            var before = provisionalTarget.Product;
            if (before.Quirks.Any(q => _rules.SingleOrDefault(r => r.Definition.Reference == q.Definition) is not { } rule ||
                ((product.Properties.Count != before.Properties.Count ||
                  NativeCraftingDestinationEligibility.QuirkPropertiesEligible(rule, q, before)) &&
                 !NativeCraftingDestinationEligibility.QuirkPropertiesEligible(rule, q, quirks.Product))))
                return Fail("transformation-destination-quirk-ineligible");
            return new(NativeCraftingPlanStatus.Resolved, quirks.Reason, materials.Resources, [], [],
                PoolSpends: pools.Spends, IntermediateUses: materials.IntermediateUses,
                Completion: NativeCraftingCompletionKind.Invocation,
                IntermediateChanges: [new(scope.OperationId.ToString("N") + ":" + scope.Invocation.Id + ":change",
                    provisionalTarget, quirks.Product)]);
        }
        return new(NativeCraftingPlanStatus.Resolved, quirks.Reason, materials.Resources, [quirks.Product], [],
            PoolSpends: pools.Spends, IntermediateUses: materials.IntermediateUses,
            Completion: NativeCraftingCompletionKind.Invocation);
    }
}
