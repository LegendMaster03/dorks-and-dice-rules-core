using System.Text.Json;

namespace RulesCore.Mechanics;

public sealed record NativeEnchantingCheckProfile(string SkillId, int Dc,
    IReadOnlyList<string> AllowedAbilities);
public sealed record NativeEnchantingRecipeProfile(
    NativeCraftingRecipeProductDefinition Product,
    IReadOnlyList<NativeCraftingMaterialRequirement> Materials,
    IReadOnlyList<NativeCraftingRecipePoolRequirement> Pools,
    string? EssenceRequirementId, int MinimumPotency, int MaximumPotency,
    IReadOnlyList<NativeCraftingReference> Essences,
    NativeEnchantingCheckProfile? Check, bool Checkless,
    string QuirkPool, IReadOnlyList<NativeCraftingReference> EligibleQuirks,
    bool CatastrophicConsumesInputs = false);
public sealed record NativeEnchantingSelection(
    IReadOnlyList<NativeCraftingMaterialAllocation> Materials,
    IReadOnlyList<NativeCraftingRecipePoolAllocation> Pools,
    string Ability, string CastingContextId);
public sealed record NativeEnchantingRoll(NativeRollMode Mode, int First,
    int? Second = null, int AdditionalModifier = 0);

/// <summary>Compiled immediate Enchanting handler. Register through Foundation
/// with a trusted exact-revision quirk rule set. Unsupported lifecycle,
/// transformation and property derivations remain unresolved.</summary>
public sealed class NativeEnchantingProcedure : INativeCraftingProcedure
{
    private const string ProcedureId = "enchanting";
    private const string Role = "crafter";
    private const string Capability = "spellcasting-capability";
    private const string ForgingCapability = "forging-capability";
    private const string Knowledge = "recipe-knowledge";
    private const string Fact = "qualification-fact";
    private const string Check = "enchanting-check";
    private readonly IReadOnlyList<NativeCraftingQuirkRule> _rules;
    public NativeEnchantingProcedure(IReadOnlyList<NativeCraftingQuirkRule> rules) =>
        _rules = Array.AsReadOnly(rules.ToArray());

    public NativeCraftingProcedureDescriptor Descriptor { get; } = new(
        ProcedureId, NativeCraftingSubsystem.Enchanting,
        new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate },
        new HashSet<string> { Capability, ForgingCapability, Knowledge, "skill-proficiency", "verified-capability" },
        new HashSet<string> { "profile", "selection" },
        new HashSet<string> { Role }, new HashSet<string> { Fact, Check, "quirk-roll", "secondary" },
        new HashSet<string> { Capability }, new HashSet<string>(), [],
        RequiredParticipantRoles: new HashSet<string> { Role },
        MandatoryRequirements: [
            new(Capability, new(Capability, Capability, Role, MaximumParticipants: 1),
                ContextualSubstitutions: new Dictionary<string, NativeCraftingContextualSubstitution> {
                    ["forging"] = new("forging", new(ForgingCapability, ForgingCapability, Role, MaximumParticipants: 1))
                }),
            new(Knowledge, new(Knowledge, Knowledge, Role, MaximumParticipants: 1))
        ],
        InheritableParticipantRoles: new HashSet<string> { Role });

    private static bool Id(string? id) => NativeCraftingQuirks.Id(id);
    private static bool Ability(string? id) => id is "strength" or "dexterity" or "constitution" or
        "intelligence" or "wisdom" or "charisma";
    private bool ValidProfile(NativeEnchantingRecipeProfile p)
    {
        var policy = new NativeCraftingRecipeDefinitionPolicy(Descriptor);
        return p.Product is not null && policy.ValidateProducts([p.Product]) &&
            p.Product.Kind is NativeCraftingProductKind.Final or NativeCraftingProductKind.Intermediate &&
            p.Product.Quantity == 1 &&
            NativeCraftingRecipeMaterials.ValidateRequirements(p.Materials) && policy.ValidatePools(p.Pools) &&
            p.MinimumPotency >= 0 && p.MaximumPotency <= 5 && p.MinimumPotency <= p.MaximumPotency &&
            p.Essences is not null && p.Essences.Count <= 128 &&
            p.Essences.All(NativeCraftingQuirks.ValidReference) && p.Essences.Distinct().Count() == p.Essences.Count &&
            (p.EssenceRequirementId is null ? p.MinimumPotency == 0 && p.Essences.Count == 0 :
                p.Essences.Count > 0 && p.Materials.Count(m => m.Id == p.EssenceRequirementId && !m.Reusable && m.RetainedQuantity == 0) == 1) &&
            p.Checkless == (p.Check is null) &&
            (p.Check is null || Id(p.Check.SkillId) && p.Check.Dc >= 0 &&
                p.Check.AllowedAbilities is { Count: > 0 and <= 6 } &&
                p.Check.AllowedAbilities.All(Ability) &&
                p.Check.AllowedAbilities.Distinct().Count() == p.Check.AllowedAbilities.Count) &&
            Id(p.QuirkPool) && p.EligibleQuirks is not null && p.EligibleQuirks.Count <= 128 &&
            p.EligibleQuirks.All(NativeCraftingQuirks.ValidReference) &&
            p.EligibleQuirks.Distinct().Count() == p.EligibleQuirks.Count;
    }
    private (NativeEnchantingRecipeProfile Profile, NativeEnchantingSelection Selection)? Configuration(NativeCraftingScope scope)
    {
        if (scope.Recipe is null || scope.Recipe.ProcedureId != ProcedureId) return null;
        var schema = new[] {
            NativeCraftingRecipeDefinitionCodec.Typed<NativeEnchantingRecipeProfile>("profile", JsonValueKind.Object, ValidProfile, required: true),
            NativeCraftingRecipeDefinitionCodec.Typed<NativeEnchantingSelection>("selection", JsonValueKind.Object,
                s => s.Materials is { Count: <= 128 } && s.Pools is { Count: <= 128 } &&
                    Ability(s.Ability) && Id(s.CastingContextId), required: true, allowOverride: true)
        };
        var resolved = NativeCraftingRecipeParameters.Resolve(scope, schema);
        if (!resolved.Resolved ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeEnchantingRecipeProfile>(resolved.Values["profile"], out var profile) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeEnchantingSelection>(resolved.Values["selection"], out var selection) ||
            profile is null || selection is null ||
            (profile.Check is not null && !profile.Check.AllowedAbilities.Contains(selection.Ability))) return null;
        return (profile, selection);
    }

    public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) =>
        scope.Context.ActivityId is null && Configuration(scope) is not null
            ? NativeCraftingExecutionKind.Immediate : null;

    public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) =>
        scope.Requirements.Any(r => r.Phase != NativeCraftingRequirementPhase.Initiation) ? null : [];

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
        NativeCraftingStep Fail(string reason, NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved) =>
            new(status, reason, [], [], []);
        if (Configuration(scope) is not { } config ||
            scope.Requirements.Any(r => r.Phase != NativeCraftingRequirementPhase.Initiation) ||
            scope.ParticipantsForRole(Role) is not { Count: 1 } actors)
            return Fail("enchanting-configuration-unresolved");
        var p = config.Profile; var selection = config.Selection; var actor = actors[0];
        var materials = NativeCraftingRecipeMaterials.Plan(scope, p.Materials, selection.Materials);
        if (materials.Status != NativeCraftingPlanStatus.Resolved)
            return Fail(materials.Issue ?? "enchanting-materials-unresolved", materials.Status);
        var pools = NativeCraftingRecipePools.Plan(scope, p.Pools, selection.Pools);
        if (pools.Status != NativeCraftingPlanStatus.Resolved)
            return Fail(pools.Issue ?? "enchanting-pools-unresolved", pools.Status);
        // Until destination eligibility is integrated, do not discard a
        // consumed existing or intermediate item's inherent properties/quirks.
        if (materials.Materials.Any(m => m.Product is not null &&
            (m.Product.Properties.Count > 0 || m.Product.Quirks.Count > 0 ||
             m.Product.ProductionReceipts is { Count: > 0 })))
            return Fail("enchanting-property-propagation-unresolved");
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
        var outcome = NativeCraftingOutcomes.Checkless();
        if (p.Check is { } check)
        {
            var definition = new NativeCraftingRecipeCheckDefinition("enchanting", Check, Role, new("enchanting-skill"));
            var context = JsonSerializer.SerializeToElement(new { recipe = scope.Recipe!.Reference,
                actor.StateRevision, check.SkillId, check.Dc, selection.Ability, selection.CastingContextId });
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
        if (outcome.Catastrophic)
            return p.CatastrophicConsumesInputs
                ? new(NativeCraftingPlanStatus.Resolved, "catastrophic", materials.Resources, [], [],
                    PoolSpends: pools.Spends, IntermediateUses: materials.IntermediateUses,
                    Completion: NativeCraftingCompletionKind.Invocation)
                : Fail("enchanting-catastrophe-consequence-unresolved");
        var product = new NativeCraftingRecipeDefinitionPolicy(Descriptor).BuildProduct(p.Product,
            scope.Invocation.Id + ":" + p.Product.Id, (_, _) => null);
        if (product is null) return Fail("enchanting-product-unresolved");
        var quirkPolicy = new NativeCraftingQuirkPolicy(NativeEnchantingEssence.ProvisionalPolicyId,
            ProcedureId, p.QuirkPool, 128, potency.TotalBoonAllowance, RequiresPotencyEvidence: true);
        var quirks = NativeCraftingQuirks.Resolve(scope, product, outcome, quirkPolicy, _rules,
            "enchanting", "quirk-roll", "secondary", p.EligibleQuirks.ToHashSet(), potency: potency);
        if (quirks.Status != NativeCraftingPlanStatus.Resolved || quirks.Product is null)
            return new(quirks.Status, quirks.Reason, [], [], quirks.RequiredInputs);
        return new(NativeCraftingPlanStatus.Resolved, quirks.Reason, materials.Resources, [quirks.Product], [],
            PoolSpends: pools.Spends, IntermediateUses: materials.IntermediateUses,
            Completion: NativeCraftingCompletionKind.Invocation);
    }
}
