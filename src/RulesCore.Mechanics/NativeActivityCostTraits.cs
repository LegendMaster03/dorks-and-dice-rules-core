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

    internal static bool Authorizes(INativeCombatActivityAuthority authority, NativeCombatActivityState state,
        NativeCombatActivityCommand command, string targetId, NativeCombatPayment baseline)
    {
        if (authority is not INativeActivityCostTraitAuthority traits ||
            traits.ResolveActivityCostTrait(state, command) is not { } evidence ||
            evidence.TargetId != targetId || !NativeCreatureAdvancement.Id(evidence.TraitId) ||
            evidence.Catalog is not { } catalog ||
            !catalog.TryGetById(evidence.TraitId, out var trait) || !NativeTraitDefinitionCatalog.IsTrait(trait))
            return false;
        return Matches(trait.Definition, targetId, baseline, command.Payment);
    }

    internal static bool Matches(JsonElement definition, string targetId, NativeCombatPayment baseline,
        NativeCombatPayment requested)
    {
        // First supported transition: same on-turn operation, different cost.
        // Reaction timing and more complex payment changes need their own receivers.
        if (baseline != NativeCombatPayment.PrimaryAction || requested != NativeCombatPayment.BonusAction ||
            definition.ValueKind != JsonValueKind.Object ||
            definition.EnumerateObject().Count(property => property.Name == "actionCostOverride") != 1 ||
            !definition.TryGetProperty("actionCostOverride", out var rule) || rule.ValueKind != JsonValueKind.Object ||
            rule.EnumerateObject().Count() != 3 ||
            rule.EnumerateObject().Select(property => property.Name).Distinct(StringComparer.Ordinal).Count() != 3)
            return false;
        string? Text(string name) => rule.TryGetProperty(name, out var value) &&
            value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        return NativeCreatureAdvancement.Id(targetId) && Text("targetId") == targetId &&
            Text("from") == "action" && Text("to") == "bonus-action";
    }
}
