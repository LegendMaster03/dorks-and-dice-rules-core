using System.Text.Json;

namespace RulesCore.Mechanics;

public enum NativeWildCookingQuality { NoBeneficialMeal, Standard, Enhanced }

public sealed record NativeWildCookingCheck(string CharacterId, string MechanicId, int SelectedDie,
    int Total, int Dc);
public sealed record NativeWildCookingOutcome(int Successes, NativeWildCookingQuality Quality);

/// <summary>Approved provisional recipe-free cooking policy. These arithmetic
/// functions do not authenticate performers, dice, materials, or eligibility.</summary>
public static class NativeWildCookingPolicy
{
    public const int Minutes = 60;
    public const int CheckCount = 3;
    public const int MaximumParticipants = 3;
    public const string CookingCompetency = "competency.cooking";

    public static int? BaseDc(int creatureProficiency) =>
        NativeHarvestingCuts.BaseDc(creatureProficiency);

    public static NativeWildCookingOutcome? Resolve(IReadOnlyList<NativeWildCookingCheck> checks)
    {
        if (checks is not { Count: CheckCount } ||
            checks.Any(c => c is null || !NativeCraftingQuirks.Id(c.CharacterId) ||
                !NativeCraftingQuirks.Id(c.MechanicId) || c.SelectedDie is < 1 or > 20 || c.Dc < 1) ||
            checks.Select(c => (c.CharacterId, c.MechanicId)).Distinct().Count() != CheckCount)
            return null;
        var successes = checks.Sum(c => c.SelectedDie == 20 ? 2 : c.Total >= c.Dc ? 1 : 0);
        return new(successes, successes < 2 ? NativeWildCookingQuality.NoBeneficialMeal :
            successes == 2 ? NativeWildCookingQuality.Standard : NativeWildCookingQuality.Enhanced);
    }
}

// Harvesting owns the preparation, quantity and quality of this exact cut.
// Portion entitlement is certified by that procedure, not by a name or CR.
// The trusted adapter must reload an independently committed Harvesting
// receipt and authenticate its exclusive current holding association.
// A candidate preparation plan or client-returned receipt is not authority.
public sealed record NativeWildCookingCut(string HoldingId, NativeHarvestingCutReceipt Receipt,
    string EvidenceId, bool Eligible)
{
    public NativeCraftingReference Definition => Receipt.Definition;
    public string SourceCreatureId => Receipt.Source.CreatureDefinition.DefinitionId;
    public string SourceOccurrenceId => Receipt.CutOccurrenceId;
    public NativeMonsterCutQuality Quality => Receipt.Quality;
    public int CreatureProficiency => Receipt.Source.ProficiencyBonus;
    public int Portions => Receipt.Portions;
}
public sealed record NativeWildCookingWindow(DateTimeOffset Start, DateTimeOffset End);
public sealed record NativeWildCookingRoll(string MechanicId, string Ability, NativeRollMode Mode,
    int First, int? Second, int Dc, int AdditionalModifier = 0);

// Definitions and properties are approved content/evidence, not arbitrary
// user-selected effects. Quality and source metadata are separately scoped.
public sealed record NativeWildCookingMealDefinition(NativeCraftingReference Definition,
    NativeCraftingReference QualityPropertyDefinition, NativeCraftingReference SourcePropertyDefinition,
    IReadOnlyList<NativeCraftingProperty> OtherProperties,
    IReadOnlyList<NativeCraftingOrdinaryPropertyDerivation> Derivations,
    NativeWildCookingBenefitChoices? BenefitChoices = null);

/// <summary>Independent authority for exact harvest occurrence, completed work,
/// GM-approved check choices and contextual modifiers, and authored meal
/// properties. Missing decisions fail closed. No general effect application,
/// inventory persistence, or new progression track is implied.</summary>
public interface INativeWildCookingEvidence
{
    NativeWildCookingCut? Cut(NativeCraftingScope scope, NativeCraftingVerifiedInput selection);
    bool? Window(NativeCraftingScope scope, NativeCraftingVerifiedInput input,
        NativeWildCookingWindow window, IReadOnlyList<NativeCraftingParticipant> participants);
    bool? Check(NativeCraftingScope scope, NativeWildCookingCut cut,
        NativeCraftingVerifiedInput input, NativeWildCookingRoll roll, int baseDc,
        NativeWildCookingWindowContext context, NativeCraftingParticipant performer,
        IReadOnlyList<NativeCraftingParticipant> assistants);
    NativeWildCookingMealDefinition? Meal(NativeCraftingScope scope, NativeWildCookingCut cut,
        NativeWildCookingOutcome outcome, string batchId);
    bool? MealDefinitionEligible(NativeCraftingScope scope, NativeWildCookingCut cut,
        NativeWildCookingOutcome outcome, NativeCraftingReference definition);
    bool? MetadataApplicable(NativeCraftingScope scope, NativeWildCookingCut cut,
        NativeWildCookingOutcome outcome, NativeCraftingProperty property);
    bool? DestinationEligible(NativeCraftingScope scope, NativeCraftingProperty property,
        NativeCraftingProduct destination);
    bool? SourceApplicable(NativeCraftingScope scope, NativeCraftingMaterialBinding source,
        NativeCraftingProperty property) => null;
    bool? DerivationAuthorized(NativeCraftingScope scope, NativeCraftingMaterialBinding source,
        NativeCraftingProperty property, NativeCraftingProduct destination) => null;
    bool? AuthorizeQualityConsumption(NativeCraftingScope scope, NativeCraftingMaterialBinding source) => null;
}

public sealed record NativeWildCookingWindowContext(NativeCraftingVerifiedInput Evidence, NativeWildCookingWindow Window);
public sealed record NativeWildCookingMealSource(NativeCraftingReference CutDefinition,
    string SourceCreatureId, string SourceOccurrenceId, NativeMonsterCutQuality CutQuality,
    int CreatureProficiency, int PortionEntitlement, string HarvestEvidenceId,
    NativeHarvestingCutReceipt HarvestReceipt);

/// <summary>Direct native Wild Cooking. This first execution slice resolves a
/// verified completed one-hour window as one atomic Foundation operation.
/// Interrupted work and an unsuccessful attempt's resource disposition are
/// intentionally unresolved, rather than silently adopting Recipe Cooking.</summary>
public sealed class NativeWildCookingProcedure(INativeWildCookingEvidence evidence) : INativeCraftingProcedure
{
    public const string ProcedureId = "wild-cooking";
    private const string Cook = "cook", Assistant = "assistant", CheckInput = "wild-check",
        CutInput = "wild-cut", WindowInput = "wild-window", CutUse = "wild-cut-use";
    private static readonly NativeCraftingProcedureDescriptor Definition = new(
        ProcedureId, NativeCraftingSubsystem.Cooking,
        new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate },
        new HashSet<string>(), new HashSet<string>(), new HashSet<string> { Cook, Assistant },
        new HashSet<string> { CutInput, WindowInput, CheckInput }, new HashSet<string>(),
        new HashSet<string>(), [], RequiredParticipantRoles: new HashSet<string> { Cook },
        ContributionKeys: new HashSet<string> { "check-1", "check-2", "check-3", "assist-1", "assist-2", "assist-3" });

    public NativeCraftingProcedureDescriptor Descriptor => Definition;
    public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) =>
        scope.Recipe is null && scope.Context.ActivityId is null ? NativeCraftingExecutionKind.Immediate : null;
    public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) => [];
    public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
        NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
        NativeCraftingRequirementOccurrenceContext occurrence) => new(null);

    public NativeCraftingStep Resolve(NativeCraftingScope scope)
    {
        static NativeCraftingStep Stop(string reason, NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved) =>
            new(status, reason, [], [], []);
        static NativeCraftingStep Pending(string key, string kind, string occurrence = "default",
            NativeCraftingInputBinding? binding = null) => new(NativeCraftingPlanStatus.NeedsInput,
                "wild-cooking-evidence-required", [], [], [new(key, kind, OccurrenceId: occurrence, Binding: binding)]);

        if (scope.Recipe is not null || scope.Context.ActivityId is not null)
            return Stop("wild-cooking-execution-unresolved");
        if (scope.InputOccurrences(CheckInput).Any(i => i.OccurrenceId is not ("check-1" or "check-2" or "check-3")) ||
            scope.InputOccurrences(CutInput).Any(i => i.OccurrenceId != "default") ||
            scope.InputOccurrences(WindowInput).Any(i => i.OccurrenceId != "default"))
            return Stop("wild-cooking-extra-evidence-unresolved");
        var cooks = scope.ParticipantsForRole(Cook).ToDictionary(p => p.CharacterId, StringComparer.Ordinal);
        var helpers = scope.ParticipantsForRole(Assistant).ToDictionary(p => p.CharacterId, StringComparer.Ordinal);
        var performers = new List<NativeCraftingParticipant>();
        var assistance = new List<NativeCraftingParticipant[]>();
        for (var i = 1; i <= NativeWildCookingPolicy.CheckCount; i++)
        {
            var contributors = scope.Contributors("check-" + i);
            if (contributors.Count != 1 || contributors[0].Role != Cook ||
                !cooks.TryGetValue(contributors[0].CharacterId, out var cook))
                return Stop("wild-cooking-check-assignment-unresolved");
            performers.Add(cook);
            var assigned = scope.Contributors("assist-" + i);
            if (assigned.Any(a => a.Role != Assistant || !helpers.ContainsKey(a.CharacterId)) ||
                assigned.Select(a => a.CharacterId).Distinct(StringComparer.Ordinal).Count() != assigned.Count)
                return Stop("wild-cooking-assistance-unresolved");
            assistance.Add(assigned.Select(a => helpers[a.CharacterId]).ToArray());
        }
        var performerIds = performers.Select(p => p.CharacterId).ToHashSet(StringComparer.Ordinal);
        var actualParticipants = performers.Concat(assistance.SelectMany(a => a))
            .DistinctBy(p => p.CharacterId, StringComparer.Ordinal).ToArray();
        if (assistance.SelectMany(a => a).Any(a => performerIds.Contains(a.CharacterId)) ||
            actualParticipants.Length > NativeWildCookingPolicy.MaximumParticipants)
            return Stop("wild-cooking-invalid-participation", NativeCraftingPlanStatus.Ineligible);

        var cutInput = scope.GetInput(CutInput);
        if (cutInput is null) return Pending(CutInput, "choice");
        if (cutInput.Origin != NativeCraftingInputOrigin.VerifiedChoice ||
            cutInput.Value.ValueKind != JsonValueKind.String ||
            cutInput.Value.GetString() is not { } selectedHolding)
            return Stop("wild-cooking-invalid-cut-selection");
        var cut = evidence.Cut(scope, cutInput);
        if (cut is null || cut.HoldingId != selectedHolding || !NativeHarvestingCuts.Valid(cut.Receipt) ||
            !NativeCraftingQuirks.Id(cut.HoldingId) || !NativeCraftingQuirks.Id(cut.EvidenceId) ||
            NativeWildCookingCatalog.Cut(scope.Catalog) is not { } currentCut ||
            cut.Definition.DefinitionId != currentCut.DefinitionId ||
            cut.Definition.SourceId != currentCut.SourceId ||
            NativeWildCookingPolicy.BaseDc(cut.CreatureProficiency) is not { } baseDc)
            return Stop("wild-cooking-cut-provenance-unresolved");
        if (!cut.Eligible || cut.Portions <= 0)
            return Stop("wild-cooking-ineligible-cut", NativeCraftingPlanStatus.Ineligible);
        // Until occurrence-specific allocation from stacked holdings exists,
        // a prepared cut must be held as one exact nonfungible source unit.
        if (!scope.Context.Holdings.TryGetValue(cut.HoldingId, out var cutHolding) ||
            cutHolding.AvailableQuantity != 1 || cutHolding.Definition != cut.Definition)
            return Stop("wild-cooking-cut-holding-unresolved");
        var materials = NativeCraftingRecipeMaterials.Plan(scope,
            [new("cut", 1, new(Definitions: [cut.Definition], ProvenanceIds: [cut.SourceOccurrenceId]))],
            [new("cut", CutUse, cut.HoldingId, 1)],
            a => new(a.MaterialId, null, cut.Definition, cut.EvidenceId, ProvenanceIds: [cut.SourceOccurrenceId]));
        if (materials.Status != NativeCraftingPlanStatus.Resolved)
            return Stop(materials.Issue ?? "wild-cooking-materials-unresolved", materials.Status);
        var source = materials.Materials.Single();
        if (source.Product is { } held)
        {
            if (held.ProductId != cut.SourceOccurrenceId ||
                !NativeCraftingQuirks.ValidProduct(held) || !NativeCraftingProvenance.Valid(held))
                return Stop("wild-cooking-cut-projection-unresolved");
            if ((held.Quirks.Count != 0 || held.ProductionReceipts?.Count > 0) &&
                (!NativeCraftingRecipeMaterials.WholeConsumption(materials, source) ||
                    evidence.AuthorizeQualityConsumption(scope, source) != true))
                return Stop("wild-cooking-quality-disposition-unresolved");
        }

        var windowInput = scope.GetInput(WindowInput);
        if (windowInput is null) return Pending(WindowInput, "event");
        if (windowInput.Origin != NativeCraftingInputOrigin.VerifiedEvent ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeWildCookingWindow>(windowInput.Value, out var window) ||
            window is null || window.End - window.Start != TimeSpan.FromMinutes(NativeWildCookingPolicy.Minutes) ||
            window.Start < cut.Receipt.CompletedAt ||
            (windowInput.EventId ?? windowInput.EvidenceId) == cut.Receipt.Check.EventId ||
            evidence.Window(scope, windowInput, window, actualParticipants) != true)
            return Stop("wild-cooking-window-unresolved");

        var checks = new List<NativeWildCookingCheck>();
        for (var i = 1; i <= NativeWildCookingPolicy.CheckCount; i++)
        {
            var actor = performers[i - 1];
            var key = "check-" + i;
            var binding = new NativeCraftingInputBinding(Cook, actor.CharacterId, key);
            var input = scope.GetInput(CheckInput, key, binding);
            if (input is null) return Pending(CheckInput, "check", key, binding);
            if (input.Origin != NativeCraftingInputOrigin.VerifiedEvent ||
                (input.EventId ?? input.EvidenceId) == cut.Receipt.Check.EventId ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeWildCookingRoll>(input.Value, out var roll) ||
                roll is null || roll.Dc < 1 ||
                !NativeCraftingQuirks.Id(roll.MechanicId) || roll.Ability is not
                    ("strength" or "dexterity" or "constitution" or "intelligence" or "wisdom" or "charisma") ||
                evidence.Check(scope, cut, input, roll, baseDc, new(windowInput, window),
                    actor, assistance[i - 1]) != true)
                return Stop("wild-cooking-check-evidence-unresolved");
            var result = ResolveCheck(scope, actor, roll);
            if (result is null) return Stop("wild-cooking-native-check-unresolved");
            checks.Add(result);
        }

        var outcome = NativeWildCookingPolicy.Resolve(checks);
        if (outcome is null) return Stop("wild-cooking-repeated-mechanic", NativeCraftingPlanStatus.Ineligible);
        if (outcome.Quality == NativeWildCookingQuality.NoBeneficialMeal)
            return Stop("wild-cooking-no-beneficial-meal-disposition-unresolved");

        var batchId = "meal-" + scope.OperationId.ToString("D") + "-" + scope.Invocation.Id;
        var meal = evidence.Meal(scope, cut, outcome, batchId);
        var canonicalMeal = NativeWildCookingCatalog.Meal(scope.Catalog);
        if (meal is null || canonicalMeal is null || meal.Definition != canonicalMeal.Definition ||
            meal.QualityPropertyDefinition != canonicalMeal.QualityPropertyDefinition ||
            meal.SourcePropertyDefinition != canonicalMeal.SourcePropertyDefinition ||
            evidence.MealDefinitionEligible(scope, cut, outcome, meal.Definition) != true ||
            meal.OtherProperties is null || meal.Derivations is null)
            return Stop("wild-cooking-meal-definition-unresolved");

        // Canonical destination/metadata definitions are required for new
        // production; the authenticated cut may carry a historical revision.
        // Derive immutable payloads from native checks and verified source facts.
        var quality = new NativeCraftingProperty("wild-cooking-quality", meal.QualityPropertyDefinition,
            batchId, NativeCraftingRecipeDefinitionCodec.Encode(outcome));
        var origin = new NativeCraftingProperty("wild-cooking-source", meal.SourcePropertyDefinition,
            cut.SourceOccurrenceId, NativeCraftingRecipeDefinitionCodec.Encode(new NativeWildCookingMealSource(
                cut.Definition, cut.SourceCreatureId, cut.SourceOccurrenceId, cut.Quality, cut.CreatureProficiency,
                cut.Portions, cut.EvidenceId, cut.Receipt)));
        var benefitDefinition = NativeWildCookingCatalog.BenefitProperty(scope.Catalog);
        var benefits = NativeWildCookingBenefits.Resolve(scope.Catalog, cut.Receipt, outcome, meal.BenefitChoices);
        if (benefitDefinition is null || benefits is null ||
            benefitDefinition == meal.QualityPropertyDefinition || benefitDefinition == meal.SourcePropertyDefinition)
            return Stop("wild-cooking-benefits-unresolved");
        var benefit = new NativeCraftingProperty("wild-cooking-benefits", benefitDefinition,
            cut.SourceOccurrenceId, NativeCraftingRecipeDefinitionCodec.Encode(benefits));
        if (meal.OtherProperties.Count > 125 || meal.Derivations.Count > 128)
            return Stop("wild-cooking-meal-property-limit");
        var metadata = new[] { quality, origin, benefit }.Concat(meal.OtherProperties).ToArray();
        if (metadata.Any(p => p is null ||
            (p.SourceOccurrenceId != batchId && p.SourceOccurrenceId != cut.SourceOccurrenceId) ||
            evidence.MetadataApplicable(scope, cut, outcome, p) != true ||
            source.Product is { } s && s.Properties.Concat(s.Quirks.SelectMany(q => q.Properties)).Any(old =>
                old.Definition == p.Definition)))
            return Stop("wild-cooking-meal-metadata-unresolved");

        var product = new NativeCraftingProduct(batchId, meal.Definition, cut.Portions,
            NativeCraftingProductKind.Final, metadata, []);
        if (!NativeCraftingQuirks.ValidProduct(product) || NativeMealPortions.PropertiesFor(product, 0) is null)
            return Stop("wild-cooking-batch-projection-unresolved");
        var projected = NativeCraftingDestinationEligibility.DeriveOrdinaryProperties(materials,
            meal.Derivations, new Dictionary<string, NativeCraftingProduct> { ["meal"] = product },
            (m, p) => evidence.SourceApplicable(scope, m, p),
            (m, p, d) => evidence.DerivationAuthorized(scope, m, p, d),
            (p, d) => evidence.DestinationEligible(scope, p, d));
        if (projected is null || !projected.TryGetValue("meal", out var derived))
            return Stop("wild-cooking-property-derivation-unresolved");
        product = derived;
        // An adapter or ordinary material derivation must not duplicate
        // native outcome, source or benefit metadata under another ID.
        foreach (var reserved in new[] { quality, origin, benefit })
            if (product.Properties.Count(p => p.Definition == reserved.Definition) != 1 ||
                !product.Properties.Any(p => p == reserved))
                return Stop("wild-cooking-reserved-metadata-conflict");
        foreach (var p in product.Properties)
            if (evidence.DestinationEligible(scope, p, product with {
                Properties = product.Properties.Where(x => x.PropertyId != p.PropertyId).ToArray() }) != true)
                return Stop("wild-cooking-destination-unresolved");

        var recorded = NativeCraftingProvenance.RecordUnmodifiedProduction(scope, product, ProcedureId,
            batchId, "wild-cooking.provisional-v1");
        if (recorded is null || NativeMealPortions.PropertiesFor(recorded, 0) is null)
            return Stop("wild-cooking-production-provenance-unresolved");
        return new(NativeCraftingPlanStatus.Resolved,
            outcome.Quality == NativeWildCookingQuality.Enhanced ? "enhanced-monster-meal" : "standard-monster-meal",
            materials.Resources, [recorded], [], Completion: NativeCraftingCompletionKind.Invocation);
    }

    private static NativeWildCookingCheck? ResolveCheck(NativeCraftingScope scope,
        NativeCraftingParticipant actor, NativeWildCookingRoll roll)
    {
        if (!scope.Catalog.TryGetById(roll.MechanicId, out var definition) || definition is null)
            return null;
        var request = actor.Character with {
            IncludeProvisionalAbilityValues = false, IncludeManualConditionBaselines = false };
        int? competencyLevel = null;
        if (definition.Category == "competency")
        {
            if (!actor.Competencies.TryGetValue(roll.MechanicId, out var state) ||
                NativeCompetencyRankNames.ForRank(state.Ranks) is null)
                return null;
            competencyLevel = NativeCompetencyRankNames.CapEffectiveLevel(state.Ranks);
        }
        else if (definition.Category == "skill")
        {
            var check = NativeHarvestingSkillChecks.Resolve(scope.Catalog, actor, roll.MechanicId,
                roll.Ability, roll.Mode, roll.First, roll.Second, roll.AdditionalModifier);
            return check is { } resolved ? new(actor.CharacterId, roll.MechanicId,
                resolved.SelectedDie, resolved.Total, roll.Dc) : null;
        }
        else return null;

        var projection = new NativeCharacterProjector(scope.Catalog).Project(request);
        if (projection.Status == "invalid" ||
            projection.AbilityImprovementChoices?.Any(c => c.Status != "resolved") == true)
            return null;
        var modifierKey = "ability." + roll.Ability + ".modifier";
        if (!projection.Values.TryGetValue(modifierKey, out var modifier) || modifier.Status != "resolved" ||
            modifier.Value is not int bonus) return null;
        var die = NativeRolls.Resolve(roll.Mode, roll.First, roll.Second);
        if (die.Status != "resolved" || die.Selected is not int selected) return null;
        var total = (long)selected + bonus + (competencyLevel ?? 0) + roll.AdditionalModifier;
        return total is >= int.MinValue and <= int.MaxValue
            ? new(actor.CharacterId, roll.MechanicId, selected, (int)total, roll.Dc) : null;
    }
}
