namespace RulesCore.Mechanics;

internal sealed record NativeCreatureEntitlementTransition(string Status, NativeHealthState? Health = null,
    IReadOnlyList<NativeResource>? Resources = null, string? Reason = null);

/// <summary>Shared read and candidate settlement for individual creatures.
/// The health/resource owners remain authoritative; this adapter never
/// stores a balance or authorizes a progression event.</summary>
internal static class NativeCreatureEntitlementSettlement
{
    internal static bool Matches(NativeEffectiveCreatureRequest request, NativeHealthState health,
        IReadOnlyList<NativeResource> resources, NativeEffectiveCreatureProjection? effective)
    {
        if (effective is null || effective.Status != "partial" || effective.OccurrenceId != request.OccurrenceId ||
            effective.DefinitionId != request.DefinitionId || health is null || resources is null ||
            health.OwnerId != request.OccurrenceId || !NativeHealthResolution.Valid(health) ||
            effective.Values.GetValueOrDefault("hit-points.maximum") is not { Status: "resolved", Value: int max } ||
            max != health.MaximumHitPoints || effective.Values.GetValueOrDefault("hit-dice.maximum")?.Status != "resolved" ||
            !effective.HitDice.ToHashSet().SetEquals(health.HitDice.Select(d => d.Entitlement)) ||
            effective.Issues.Any(i => i.Code == "resource-entitlements-unresolved") ||
            resources.Any(r => r is null || r.Current is not int current || current < 0 || current > r.Maximum) ||
            resources.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != resources.Count)
            return false;
        return effective.Resources.ToHashSet().SetEquals(resources.Select(r => r with { Current = null }));
    }

    // A suspension preserves the old remaining balances. Capacity growth is
    // not a rest: only the newly earned dice can increase the old balance.
    // Resource growth retains the ordinary maximum-increase rule (no refill).
    // Replacements, loss of parked capacity and changed terms remain separate.
    internal static bool MatchesRetainedRestoration(NativeCreatureAdvancementSuspension retained,
        IReadOnlyList<NativeHitDieEntitlement> dice, IReadOnlyList<NativeResource> resources,
        IReadOnlyDictionary<string, int> newDice, IReadOnlyDictionary<string, int> newResources,
        bool reconcileGrowth)
    {
        if (dice.Count != retained.HitDice.Count || resources.Count != retained.Resources.Count ||
            newDice.Count != retained.HitDice.Count || newResources.Count != retained.Resources.Count)
            return false;
        foreach (var old in retained.HitDice)
        {
            var previous = old.Entitlement;
            var next = dice.SingleOrDefault(p => p.OccurrenceId == previous.OccurrenceId);
            if (next is null || next.SourceId != previous.SourceId || next.Faces != previous.Faces ||
                next.Maximum < previous.Maximum || !reconcileGrowth && next.Maximum != previous.Maximum ||
                !newDice.TryGetValue(previous.OccurrenceId, out int balance) || balance < old.Remaining ||
                balance > old.Remaining + (next.Maximum - previous.Maximum))
                return false;
        }
        foreach (var old in retained.Resources)
        {
            var next = resources.SingleOrDefault(p => p.Id == old.Id);
            if (next is null || next.Current is not null || next.Recovery != old.Recovery ||
                next.SpellLevel != old.SpellLevel || next.Maximum < old.Maximum ||
                !reconcileGrowth && next.Maximum != old.Maximum ||
                !newResources.TryGetValue(old.Id, out int balance) || balance != old.Current)
                return false;
        }
        return true;
    }

    internal static NativeCreatureEntitlementTransition Receive(NativeEffectiveCreatureRequest request, long stateRevision,
        NativeHealthState currentHealth, IReadOnlyList<NativeResource> currentResources,
        NativeEffectiveCreatureProjection? effective,
        IReadOnlyDictionary<string, int>? newHitDice, IReadOnlyDictionary<string, int>? newResources,
        NativeHealthResolution.EntitlementLoss? healthLoss, IReadOnlyDictionary<string, int?>? resourceLoss,
        IReadOnlyDictionary<string, int>? increasedHitDice = null)
    {
        if (effective is not { Status: "partial" } || effective.OccurrenceId != request.OccurrenceId ||
            effective.DefinitionId != request.DefinitionId || currentHealth.OwnerId != request.OccurrenceId ||
            effective.Values.GetValueOrDefault("hit-points.maximum") is not { Status: "resolved", Value: int maximum } ||
            effective.Values.GetValueOrDefault("hit-dice.maximum")?.Status != "resolved" ||
            effective.Issues.Any(i => i.Code == "resource-entitlements-unresolved"))
            return new("unresolved-individual-state", Reason: "Proposed effective individual entitlements unresolved.");
        var empty = new Dictionary<string, int>(StringComparer.Ordinal);
        var health = NativeHealthResolution.ReceiveEntitlementChange(currentHealth,
            maximum, effective.HitDice, newHitDice ?? empty, healthLoss, increasedHitDice);
        if (health.Status != "resolved" || health.State is null)
            return new(health.Status, Reason: health.Reason ?? "Health entitlement change rejected.");
        var resources = NativeResourceResolution.ReceiveEntitlementChange(currentResources,
            effective.Resources, newResources ?? empty, resourceLoss);
        if (resources.Status != "resolved" || resources.Resources is null)
            return new(resources.Status, Reason: resources.Reason ?? "Resource entitlement change rejected.");
        var changedResources = currentResources.ToHashSet().SetEquals(resources.Resources) ? null : resources.Resources;
        if (changedResources is not null && stateRevision == long.MaxValue)
            return new("stale-revision", Reason: "Individual state revision exhausted.");
        return new("resolved", health.State != currentHealth ? health.State : null, changedResources);
    }
}
