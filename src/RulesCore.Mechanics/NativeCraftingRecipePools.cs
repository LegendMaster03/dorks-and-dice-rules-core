namespace RulesCore.Mechanics;

/// <summary>Source-authored cost for an exact general resource. A currency
/// amount is supported only when the authoritative resource already represents
/// that denomination/unit. No exchange rates, coin conversion or new wallet.</summary>
public sealed record NativeCraftingRecipePoolRequirement(string Id, string ParticipantRole,
    string ResourceId, int Amount, NativeCraftingReference? Spell = null, bool AllowSplit = false,
    string? ContributionKey = null);

public sealed record NativeCraftingRecipePoolAllocation(string RequirementId, string UseId,
    string CharacterId, int Amount, string? SpellEventId = null);

public sealed record NativeCraftingRecipePoolPlan(NativeCraftingPlanStatus Status,
    IReadOnlyList<NativeCraftingPoolSpend> Spends, string? Issue = null);

/// <summary>Read-only allocation against provisional Foundation balances.
/// The handler selects the due authored costs and independently verified
/// allocations. Return the spends or record them once; never both.</summary>
public static class NativeCraftingRecipePools
{
    public static bool ValidateRequirements(IReadOnlyList<NativeCraftingRecipePoolRequirement>? requirements)
    {
        if (requirements is null || requirements.Count > 128) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        return requirements.All(r => r is not null && Id(r.Id) && ids.Add(r.Id) &&
            Id(r.ParticipantRole) && Id(r.ResourceId) && r.Amount > 0 &&
            (r.ContributionKey is null || Id(r.ContributionKey)) &&
            (r.Spell is null || (ReferenceValid(r.Spell) && !r.AllowSplit)));
    }

    public static NativeCraftingRecipePoolPlan Plan(NativeCraftingScope scope,
        IReadOnlyList<NativeCraftingRecipePoolRequirement> requirements,
        IReadOnlyList<NativeCraftingRecipePoolAllocation> allocations)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(requirements);
        ArgumentNullException.ThrowIfNull(allocations);
        NativeCraftingRecipePoolPlan Fail(string issue, bool ineligible = false) =>
            new(ineligible ? NativeCraftingPlanStatus.Ineligible : NativeCraftingPlanStatus.Unresolved,
                [], issue);
        if (!ValidateRequirements(requirements) || allocations.Count > 128)
            return Fail("invalid-recipe-pool-requirements");

        var byId = requirements.ToDictionary(r => r.Id, StringComparer.Ordinal);
        var remaining = requirements.ToDictionary(r => r.Id, r => r.Amount, StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        var events = new HashSet<string>(StringComparer.Ordinal);
        var balances = new Dictionary<(string Character, string Resource), int>();
        var spends = new List<NativeCraftingPoolSpend>();
        foreach (var allocation in allocations)
        {
            if (allocation is null || !Id(allocation.UseId) || !used.Add(allocation.UseId) ||
                !Id(allocation.CharacterId) || !Id(allocation.RequirementId) ||
                !byId.TryGetValue(allocation.RequirementId, out var requirement) ||
                allocation.Amount <= 0 || allocation.Amount > remaining[requirement.Id] ||
                (!requirement.AllowSplit && allocation.Amount != requirement.Amount))
                return Fail("invalid-recipe-pool-allocation");
            if (!scope.ParticipantsForRole(requirement.ParticipantRole)
                .Any(p => p.CharacterId == allocation.CharacterId) ||
                (requirement.ContributionKey is { } key && !scope.Contributors(key)
                    .Any(c => c.Role == requirement.ParticipantRole && c.CharacterId == allocation.CharacterId)))
                return Fail("pool-performer-not-authorized");

            var pool = scope.RemainingResource(allocation.CharacterId, requirement.ResourceId);
            if (pool is null || pool.Current is not int current ||
                pool.Maximum < 0 || current < 0 || current > pool.Maximum)
                return Fail("recipe-pool-unresolved");
            if (requirement.Spell is not null || pool.SpellLevel is not null || allocation.SpellEventId is not null)
            {
                // A spell expenditure is not a generic pool debit. Require the
                // exact authored spell, performer, pool, amount and event.
                if (requirement.Spell is null || !Id(allocation.SpellEventId) ||
                    !events.Add(allocation.SpellEventId!) ||
                    !scope.Context.SpellExpenditures.Any(s =>
                        s.EventId == allocation.SpellEventId &&
                        s.CharacterId == allocation.CharacterId &&
                        s.ResourceId == requirement.ResourceId &&
                        s.Amount == allocation.Amount && s.Spell == requirement.Spell))
                    return Fail("recipe-spell-expenditure-unverified");
            }
            var identity = (allocation.CharacterId, requirement.ResourceId);
            var prior = balances.GetValueOrDefault(identity, current);
            var change = NativeResourceResolution.Spend(pool, prior, allocation.Amount);
            if (change.Status != "resolved" || change.Current is not int next)
                return Fail("recipe-pool-insufficient", change.Status == "insufficient-resource");
            balances[identity] = next;
            remaining[requirement.Id] -= allocation.Amount;
            spends.Add(new(allocation.UseId, allocation.CharacterId,
                requirement.ResourceId, allocation.Amount, allocation.SpellEventId));
        }

        if (remaining.Values.Any(n => n != 0)) return Fail("incomplete-recipe-pool-allocation");
        return new(NativeCraftingPlanStatus.Resolved, spends.ToArray());
    }

    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 200;
    private static bool ReferenceValid(NativeCraftingReference? value) =>
        value is not null && Id(value.DefinitionId) && Id(value.SourceId) && Id(value.Revision);
}
