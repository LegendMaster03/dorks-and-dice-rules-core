namespace RulesCore.Mechanics;

/// <summary>One feature-authorized ingredient and its selected ordinary
/// property. The existing recipe evidence owner must verify the exact
/// selection, compatibility, preparation-time commitment and property
/// eligibility; no client route accepts this as recipe authoring.</summary>
public sealed record NativeBardCulinaryRecipeExtension(NativeBardCulinarySource Source,
    NativeCraftingReference Recipe, NativeCraftingReference Ingredient,
    NativeCraftingMaterialAllocation Allocation, string SourcePropertyId,
    string DestinationPropertyId, NativeCraftingReference PropertyDefinition)
{
    public NativeCraftingMaterialRequirement Requirement => new(Allocation.RequirementId,
        Allocation.Quantity, new(Definitions: [Ingredient]));
}

public static class NativeBardCulinaryExploration
{
    internal static bool Valid(NativeBardCulinaryRecipeExtension extension, string cookId,
        NativeCraftingReference recipe, string fingerprint) =>
        NativeBardCulinary.Source(extension.Source) && extension.Source.BardId == cookId &&
        extension.Source.Binding.Character!.Fingerprint == fingerprint &&
        extension.Recipe == recipe && NativeCraftingQuirks.ValidReference(extension.Ingredient) &&
        !extension.Ingredient.DefinitionId.StartsWith("item.crafting-essence.", StringComparison.Ordinal) &&
        extension.Allocation is { Quantity: > 0, RetainedQuantity: 0, OptionId: "default",
            ProducerInvocationId: null } allocation &&
        NativeCraftingQuirks.Id(allocation.RequirementId) && NativeCraftingQuirks.Id(allocation.UseId) &&
        NativeCraftingQuirks.Id(allocation.MaterialId) &&
        NativeCraftingQuirks.Id(extension.SourcePropertyId) &&
        NativeCraftingQuirks.Id(extension.DestinationPropertyId) &&
        NativeCraftingQuirks.ValidReference(extension.PropertyDefinition);

    internal static bool Successful(NativeCraftingOutcome outcome) =>
        !outcome.Catastrophic && (outcome.Margin is null or >= 0);
}

public sealed record NativeBardDegustationContext(NativeBardCulinarySource Source,
    NativeCraftingProduct Meal, long PortionIndex, bool Accessible, bool AppropriateSenses,
    long ExaminationSeconds, IReadOnlySet<string> CulinaryPropertyIds,
    IReadOnlySet<string> CulinaryQuirkIds, IReadOnlySet<NativeMealEffectDisclosure> CulinaryEffects);
public sealed record NativeBardDegustationResult(string Status, NativeMealVisibilityView? View = null);

public enum NativeBardChefTrigger { RefreshmentConsumed, InspirationDieExpended }
public enum NativeBardChefAction { WeaponAttack, Movement }
public sealed record NativeBardChefContext(NativeBardCulinarySource Source,
    string TriggerEventId, NativeBardChefTrigger Trigger, string TriggerSourceBardId,
    string AllyId, decimal DistanceFeet, bool Perceived, bool Willing,
    bool AbleToAct, bool ReactionAvailable, bool AlreadyDirectedThisRound,
    bool RecursiveTrigger, long Revision);
public sealed record NativeBardChefCommand(string EventId, long ExpectedRevision,
    NativeBardChefAction Action, bool PermittedAttackOrMovement, decimal? ApplicableSpeedFeet = null);
public sealed record NativeBardChefResult(string Status, long? NextRevision = null,
    string? AllyId = null, string? TriggerEventId = null, bool OneWeaponAttack = false,
    decimal? MaximumMovementFeet = null, bool SuppressApplicableOpportunityAttacks = false);

/// <summary>Existing visibility and action owners must verify exact meal
/// properties/disclosure eligibility and actual triggering event, reaction,
/// distance, perception and lawful immediate ally action. No new combat
/// turn or unrelated effect authority is implied.</summary>
public interface INativeBardCulinaryTechniqueAuthority
{
    bool AuthorizesAssessment(NativeBardDegustationContext context);
    bool AuthorizesDirection(NativeBardChefContext context, NativeBardChefCommand command);
}

public static class NativeBardCulinaryTechniques
{
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;

    public static NativeBardDegustationResult Assess(NativeBardDegustationContext context,
        INativeBardCulinaryTechniqueAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(authority);
        if (!NativeBardCulinary.Technique(context.Source, NativeBardCulinary.DegustationId, 3))
            return new("technique-unavailable");
        if (!context.Accessible || !context.AppropriateSenses || context.ExaminationSeconds < 60)
            return new("examination-incomplete");
        if (context.Meal is null || !authority.AuthorizesAssessment(context))
            return new("assessment-unresolved");
        var view = NativeMealVisibility.Project(context.Meal, context.PortionIndex,
            context.CulinaryPropertyIds, context.CulinaryQuirkIds, context.CulinaryEffects);
        return view is null ? new("assessment-unresolved") : new("resolved", view);
    }

    public static NativeBardChefResult Direct(NativeBardChefContext context, NativeBardChefCommand command,
        INativeBardCulinaryTechniqueAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (context.Revision < 0 || context.Revision == long.MaxValue ||
            context.Revision != command.ExpectedRevision) return new("stale-revision");
        if (!NativeBardCulinary.Technique(context.Source, NativeBardCulinary.ChefId, 6))
            return new("technique-unavailable");
        if (!Id(command.EventId) || !Id(context.TriggerEventId) || command.EventId == context.TriggerEventId ||
            !Id(context.AllyId) || context.AllyId == context.Source.BardId ||
            !Enum.IsDefined(context.Trigger) || context.TriggerSourceBardId != context.Source.BardId ||
            context.DistanceFeet is < 0 or > 60 || !context.Perceived || !context.Willing ||
            !context.AbleToAct || !context.ReactionAvailable || context.AlreadyDirectedThisRound ||
            context.RecursiveTrigger || !Enum.IsDefined(command.Action) || !command.PermittedAttackOrMovement)
            return new("ineligible-direction");
        if (command.Action == NativeBardChefAction.Movement
            ? command.ApplicableSpeedFeet is not (> 0 and <= 1000000)
            : command.ApplicableSpeedFeet is not null)
            return new("action-unresolved");
        if (!authority.AuthorizesDirection(context, command)) return new("unauthorized");
        // A successful result spends the Bard's reaction at the host, not
        // the ally's reaction. Movement maximum is exact half speed; the
        // ordinary movement rules handle legal increments and path.
        return command.Action == NativeBardChefAction.WeaponAttack
            ? new("resolved", context.Revision + 1, context.AllyId, context.TriggerEventId, OneWeaponAttack: true)
            : new("resolved", context.Revision + 1, context.AllyId, context.TriggerEventId,
                MaximumMovementFeet: command.ApplicableSpeedFeet / 2m, SuppressApplicableOpportunityAttacks: true);
    }
}
