using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Host-verified source snapshot. Projection alone is not proof of ownership.</summary>
public sealed record NativeBardSharedFeatureSource(string BardId, int BardLevel,
    NativeCharacterProjection Character);

public sealed record NativeBardRestorationContext(NativeBardSharedFeatureSource Source,
    string RecipientId, string RestEventId, long Revision, NativeRecoveryEvent Rest,
    int HitDiceSpent, bool ExperiencedExpression, bool HealingEligible,
    bool AlreadyBenefited);
public sealed record NativeBardRestorationCommand(string EventId, long ExpectedRevision, int HealingRoll);

public enum NativeBardLoreTopic { ObscureLore, Legends, CulturalTraditions, ArtisticKnowledge }
public sealed record NativeBardKnowledgeContext(NativeBardSharedFeatureSource Source,
    string CheckEventId, string SkillId, NativeRollContext Roll,
    NativeBardLoreTopic Topic, bool IsEligibleRecallCheck,
    IReadOnlyList<string> ConditionIds, NativeEffectContext? EffectFacts = null,
    bool OtherAdvantage = false, bool OtherDisadvantage = false);

public enum NativeBardCountercharmTrigger { Fear, Charm }
public sealed record NativeBardCountercharmContext(NativeBardSharedFeatureSource Source,
    string RecipientId, string FailedSaveEventId, long Revision,
    NativeBardCountercharmTrigger Trigger, bool FailedEligibleSave,
    bool EligibleRecipient, bool PerceivesExpression, decimal DistanceFeet,
    bool ReactionAvailable, bool AlreadyCountercharmed,
    NativeRollContext Roll, IReadOnlyList<string> ConditionIds,
    NativeEffectContext? EffectFacts = null, bool OtherAdvantage = false,
    bool OtherDisadvantage = false);
public sealed record NativeBardCountercharmCommand(string EventId, long ExpectedRevision);

/// <summary>
/// Verify current source, recipient and exact task/rest/save evidence, game
/// revision, eligibility, dice and conditions. For restoration, enforce the
/// one-benefit-per-recipient-per-rest rule across source Bards. For Countercharm,
/// enforce one reaction grant per failed save across sources. Commit the event,
/// healing or reaction and reroll permission atomically at the owning host.
/// There is no default permissive authority or public execution endpoint.
/// </summary>
public interface INativeBardSharedFeatureAuthority
{
    bool AuthorizesRestoration(NativeBardRestorationContext context, NativeBardRestorationCommand command);
    bool AuthorizesKnowledge(NativeBardKnowledgeContext context);
    bool AuthorizesCountercharm(NativeBardCountercharmContext context, NativeBardCountercharmCommand command);
}

/// <summary>
/// Proposed contribution, not a second rest/HP implementation. The existing
/// HP owner applies ordinary healing constraints and records the event.
/// </summary>
public sealed record NativeBardRestorationResult(string Status, int? HealingContribution = null,
    long? NextRevision = null, string? Reason = null);

/// <summary>Reroll permission binds to the exact original save, not a new save or automatic success.</summary>
public sealed record NativeBardCountercharmResult(string Status, NativeRollMode? Mode = null,
    string? FailedSaveEventId = null, long? NextRevision = null, string? Reason = null,
    IReadOnlyList<NativeIssue>? Issues = null);

public static class NativeBardSharedFeatures
{
    private const string Knowledge = "class-feature.bard.bardic-knowledge";
    private const string Restoration = "class-feature.bard.restorative-expression";
    private const string Countercharm = "class-feature.bard.countercharm-level-6";

    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 160;
    private static bool Revision(long current, long expected) =>
        current >= 0 && current < long.MaxValue && current == expected;
    private static bool Earned(NativeBardSharedFeatureSource source, string feature, int minimum) =>
        source is not null && Id(source.BardId) && source.BardLevel >= minimum &&
        source.BardLevel <= 20 && source.Character is not null &&
        source.Character.Status != "invalid" &&
        source.Character.FeatureIds.Contains(feature, StringComparer.Ordinal);

    private static bool CatalogMatches(NativeCatalogSnapshot catalog, NativeBardSharedFeatureSource source) =>
        source.Character.RulesetId == catalog.RulesetId && source.Character.Fingerprint == catalog.Fingerprint;

    public static NativeBardRestorationResult Restore(NativeBardRestorationContext context,
        NativeBardRestorationCommand command, INativeBardSharedFeatureAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!Revision(context.Revision, command.ExpectedRevision))
            return new("stale-revision", Reason: "The rest and recipient snapshot is stale.");
        if (!Earned(context.Source, Restoration, 2))
            return new("feature-unavailable", Reason: "Restorative Expression is not earned.");
        if (!Id(context.RecipientId) || !Id(context.RestEventId) || !Id(command.EventId) ||
            command.EventId == context.RestEventId || context.HitDiceSpent < 0)
            return new("invalid-input", Reason: "Valid rest, recipient and benefit events are required.");
        if (context.Rest != NativeRecoveryEvent.ShortRest || context.HitDiceSpent == 0 ||
            !context.ExperiencedExpression || !context.HealingEligible)
            return new("ineligible-rest", Reason: "An eligible Short Rest participant must spend a Hit Die and experience the expression.");
        if (context.AlreadyBenefited)
            return new("already-benefited", Reason: "The recipient already received Restorative Expression for this rest.");
        var faces = NativeBardIndependentMechanics.RestorativeExpressionDieFaces(context.Source.BardLevel);
        var roll = NativeRolls.Resolve(NativeRollMode.Normal, command.HealingRoll, sides: faces);
        if (roll.Status != "resolved" || roll.Selected is not int amount)
            return new("invalid-roll", Reason: "A valid supplied restorative die roll is required.");
        if (!authority.AuthorizesRestoration(context, command))
            return new("unauthorized", Reason: "The host did not verify the rest and healing evidence.");
        return new("resolved", amount, context.Revision + 1);
    }

    /// <summary>Translate an authorized Restorative Expression into the
    /// general rest contribution. The enclosing rest must independently
    /// verify source evidence, exact recipient/rest and actual dice spent.</summary>
    public static NativeRestHealingContribution? PlanRestHealing(NativeBardRestorationContext context,
        NativeBardRestorationCommand command, INativeBardSharedFeatureAuthority authority)
    {
        var result = Restore(context, command, authority);
        return result.Status == "resolved" && result.HealingContribution is int amount
            ? new(command.EventId, Restoration, Restoration, amount, 1)
            : null;
    }

    public static NativeConditionRollMode ResolveKnowledge(NativeCatalogSnapshot catalog,
        NativeBardKnowledgeContext context, INativeBardSharedFeatureAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(authority);
        NativeConditionRollMode Fail(string status, string detail) =>
            new(status, null, [new(status, "bardic-knowledge", detail)]);
        if (!Earned(context.Source, Knowledge, 1) || !CatalogMatches(catalog, context.Source))
            return Fail("feature-unavailable", "Bardic Knowledge is not earned in this catalog.");
        if (!Id(context.CheckEventId) || !Id(context.SkillId) || context.Roll is null ||
            context.ConditionIds is null || context.ConditionIds.Count > 64 ||
            context.Roll.AppliesTo != "ability-check" || context.Roll.Subject != "affected-creature" ||
            context.Roll.Ability is not ("strength" or "dexterity" or "constitution" or "intelligence" or "wisdom" or "charisma") ||
            !NativeCharacterTrainingComposer.IsSelectableSkill(catalog, context.SkillId) ||
            !Enum.IsDefined(context.Topic) || !context.IsEligibleRecallCheck)
            return Fail("ineligible-check", "An eligible native Skill recall check with an explicit governing ability is required.");
        if (!authority.AuthorizesKnowledge(context))
            return Fail("unauthorized", "The host did not verify the exact recall task and other roll effects.");
        // No new lore check, automatic success, or proficiency grant.
        return NativeConditionEffects.RollModeWithVerifiedGrants(catalog, context.ConditionIds,
            context.Roll, context.EffectFacts, true, context.OtherDisadvantage);
    }

    public static NativeBardCountercharmResult ResolveCountercharm(NativeCatalogSnapshot catalog,
        NativeBardCountercharmContext context, NativeBardCountercharmCommand command,
        INativeBardSharedFeatureAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        NativeBardCountercharmResult Fail(string status, string reason) => new(status, Reason: reason);
        if (!Revision(context.Revision, command.ExpectedRevision))
            return Fail("stale-revision", "The save or reaction snapshot is stale.");
        if (!Earned(context.Source, Countercharm, 6) || !CatalogMatches(catalog, context.Source))
            return Fail("feature-unavailable", "Countercharm is not earned in this catalog.");
        if (!Id(context.RecipientId) || !Id(context.FailedSaveEventId) || !Id(command.EventId) ||
            context.FailedSaveEventId == command.EventId || context.Roll is null ||
            context.Roll.AppliesTo != "saving-throw" || context.Roll.Subject != "affected-creature" ||
            context.ConditionIds is null || context.ConditionIds.Count > 64 ||
            !Enum.IsDefined(context.Trigger))
            return Fail("invalid-input", "The exact original fear or charm save and reaction event are required.");
        if (!context.FailedEligibleSave || !context.EligibleRecipient || !context.PerceivesExpression ||
            context.DistanceFeet is < 0 or > 30 || !context.ReactionAvailable)
            return Fail("ineligible-save", "A failed eligible save within range, perception and an available reaction are required.");
        if (context.AlreadyCountercharmed)
            return Fail("already-countercharmed", "The original save already received Countercharm.");
        if (!authority.AuthorizesCountercharm(context, command))
            return Fail("unauthorized", "The host did not verify the exact failed save and reaction.");
        var mode = NativeConditionEffects.RollModeWithVerifiedGrants(catalog, context.ConditionIds,
            context.Roll, context.EffectFacts, true, context.OtherDisadvantage);
        if (mode.Status != "resolved" || mode.Mode is null)
            return new("unresolved-roll-mode", Reason: "The applicable reroll mode is unresolved.", Issues: mode.Issues);
        // A resolved transition authorizes only the reroll. The host must
        // spend the reaction and issue the unique reroll permission atomically.
        return new("resolved", mode.Mode, context.FailedSaveEventId, context.Revision + 1);
    }
}
