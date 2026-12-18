using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>The trusted activity owner binds the applied trait and exact
/// target to the owned actor, ability, encounter and current revisions.
/// A trait definition by itself is not evidence that the actor has it.</summary>
public sealed record NativeActivityCostTraitEvidence(NativeCatalogSnapshot Catalog, string TraitId, string TargetId);

public interface INativeActivityCostTraitAuthority : INativeCombatActivityAuthority
{
    NativeActivityCostTraitEvidence? ResolveActivityCostTrait(
        NativeCombatActivityState state, NativeCombatActivityCommand command);
}

internal static class NativeActivityCostTraits
{
    internal const string Disengage = "activity.disengage";
    internal const string Reload = "activity.reload";
    internal const string Draw = "activity.draw";

    internal static bool Authorizes(INativeCombatActivityAuthority authority, NativeCombatActivityState state,
        NativeCombatActivityCommand command, string targetId, NativeCombatPayment baseline) =>
        authority is INativeActivityCostTraitAuthority traits &&
        traits.ResolveActivityCostTrait(state, command) is { } evidence && evidence.TargetId == targetId &&
        Resolve(evidence.Catalog, evidence.TraitId, targetId, baseline) == command.Payment;

    // Call only after the owning procedure verifies the actor's trait grant
    // and the activity's original authored cost. Never feed a modified cost
    // back through the table: the override is a single transition.
    internal static NativeCombatPayment? Resolve(NativeCatalogSnapshot catalog, string traitId,
        string targetId, NativeCombatPayment baseline) =>
        catalog is not null && NativeCreatureAdvancement.Id(traitId) &&
        catalog.TryGetById(traitId, out var trait) && NativeTraitDefinitionCatalog.IsTrait(trait)
            ? Resolve(trait.Definition, targetId, baseline) : null;

    internal static bool Matches(JsonElement definition, string targetId, NativeCombatPayment baseline,
        NativeCombatPayment requested) => Resolve(definition, targetId, baseline) == requested;

    private static NativeCombatPayment? Resolve(JsonElement definition, string targetId, NativeCombatPayment baseline)
    {
        if (definition.ValueKind != JsonValueKind.Object ||
            definition.EnumerateObject().Count(property => property.Name == "actionCostOverride") != 1 ||
            !definition.TryGetProperty("actionCostOverride", out var rule) || rule.ValueKind != JsonValueKind.Object ||
            rule.EnumerateObject().Count() != 3 ||
            rule.EnumerateObject().Select(property => property.Name).Distinct(StringComparer.Ordinal).Count() != 3)
            return null;
        string? Text(string name) => rule.TryGetProperty(name, out var value) &&
            value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        if (!NativeCreatureAdvancement.Id(targetId) || Text("targetId") != targetId ||
            ReadPayment(Text("from")) != baseline)
            return null;
        // These are on-turn cost changes only. No trigger or timing change,
        // no attack replacement and no transition to or from a Reaction.
        return (baseline, ReadPayment(Text("to"))) switch
        {
            (NativeCombatPayment.PrimaryAction, NativeCombatPayment.BonusAction) => NativeCombatPayment.BonusAction,
            (NativeCombatPayment.PrimaryAction, NativeCombatPayment.ObjectInteraction) => NativeCombatPayment.ObjectInteraction,
            (NativeCombatPayment.ObjectInteraction, NativeCombatPayment.None) => NativeCombatPayment.None,
            _ => null
        };
    }

    internal static NativeCombatPayment? ReadPayment(string? value) => value switch
    {
        "action" => NativeCombatPayment.PrimaryAction,
        "bonus-action" => NativeCombatPayment.BonusAction,
        "object-interaction" => NativeCombatPayment.ObjectInteraction,
        "free-activity" => NativeCombatPayment.None,
        _ => null
    };

    internal static string? PaymentId(NativeCombatPayment payment) => payment switch
    {
        NativeCombatPayment.PrimaryAction => "action",
        NativeCombatPayment.BonusAction => "bonus-action",
        NativeCombatPayment.ObjectInteraction => "object-interaction",
        NativeCombatPayment.None => "free-activity",
        _ => null
    };
}
