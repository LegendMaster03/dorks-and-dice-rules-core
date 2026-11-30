namespace RulesCore.Mechanics;

// A policy classifies a check, not a product or expenditure. The first band
// covers all margins below the next threshold.
public sealed record NativeCraftingOutcomeBand(long MinimumMargin, int Boons, int Flaws,
    bool Catastrophic = false);
public sealed record NativeCraftingOutcome(long? Margin, int Boons, int Flaws, bool Catastrophic);
public static class NativeCraftingOutcomes
{
    public static IReadOnlyList<NativeCraftingOutcomeBand> ProvisionalManufacturing { get; } =
        Array.AsReadOnly<NativeCraftingOutcomeBand>([
            new(long.MinValue, 0, 0, true), new(-12, 0, 3), new(-8, 0, 2),
            new(-4, 0, 1), new(0, 0, 0), new(5, 1, 0), new(9, 2, 0), new(13, 3, 0)]);
    public static NativeCraftingOutcome? Resolve(int total, int dc,
        IReadOnlyList<NativeCraftingOutcomeBand> policy)
    {
        if (policy is null || policy.Count is < 1 or > 128 ||
            policy[0]?.MinimumMargin != long.MinValue ||
            policy.Any(b => b is null || b.Boons is < 0 or > 128 ||
                b.Flaws is < 0 or > 128 || b.Boons + b.Flaws > 128 ||
                (b.Catastrophic && (b.Boons != 0 || b.Flaws != 0)))) return null;
        for (var i = 1; i < policy.Count; i++)
            if (policy[i - 1].MinimumMargin >= policy[i].MinimumMargin) return null;
        var margin = (long)total - dc;
        var band = policy.Last(b => b.MinimumMargin <= margin);
        return new(margin, band.Boons, band.Flaws, band.Catastrophic);
    }

    // Only the procedure can authorize a checkless production path.
    public static NativeCraftingOutcome Checkless() => new(null, 0, 0, false);
}

// Policy values are compiled/authorized procedure data, not caller-selected
// rarity or power claims. A zero potency can represent no essence only if
// the invoking procedure explicitly authorizes it.
public sealed record NativeCraftingEssence(NativeCraftingReference Definition,
    string HoldingId, int Potency);
public sealed record NativeCraftingPotencyBand(int MinimumPotency, int TotalBoonAllowance);
public sealed record NativeCraftingPotencyResult(NativeCraftingEssence? Essence, int Potency,
    bool Eligible, int TotalBoonAllowance);
public static class NativeCraftingPotency
{
    internal static bool ValidResult(NativeCraftingPotencyResult? result) =>
        result is not null && result.Eligible && result.TotalBoonAllowance is >= 0 and <= 128 &&
        result.Potency >= 0 && (result.Essence is null ? result.Potency == 0 :
            result.Potency > 0 && result.Essence.Potency == result.Potency &&
            NativeCraftingQuirks.ValidReference(result.Essence.Definition) && NativeCraftingQuirks.Id(result.Essence.HoldingId));

    // Map the exact independently verified holding definition to an authorized
    // potency. Resource expenditure remains owned by the invoking procedure.
    public static NativeCraftingPotencyResult? EvaluateHolding(NativeCraftingScope scope,
        string holdingId, IReadOnlyDictionary<NativeCraftingReference, int> authorizedPotencies,
        int minimumPotency, IReadOnlyList<NativeCraftingPotencyBand> policy)
    {
        if (scope is null || !NativeCraftingQuirks.Id(holdingId) || authorizedPotencies is null ||
            !scope.Context.Holdings.TryGetValue(holdingId, out var holding) ||
            scope.RemainingHoldingQuantity(holdingId) is not > 0 ||
            !authorizedPotencies.TryGetValue(holding.Definition, out var potency)) return null;
        return Evaluate(new(holding.Definition, holdingId, potency), minimumPotency, policy);
    }

    public static NativeCraftingPotencyResult? Evaluate(NativeCraftingEssence? essence,
        int minimumPotency, IReadOnlyList<NativeCraftingPotencyBand> policy)
    {
        if (minimumPotency < 0 || policy is null || policy.Count is < 1 or > 128 ||
            policy[0]?.MinimumPotency != 0 ||
            policy.Any(b => b is null || b.MinimumPotency < 0 ||
                b.TotalBoonAllowance is < 0 or > 128) ||
            (essence is not null && (essence.Potency <= 0 ||
                !NativeCraftingQuirks.ValidReference(essence.Definition) ||
                !NativeCraftingQuirks.Id(essence.HoldingId)))) return null;
        for (var i = 1; i < policy.Count; i++)
            if (policy[i - 1].MinimumPotency >= policy[i].MinimumPotency) return null;
        var potency = essence?.Potency ?? 0;
        return new(essence, potency, potency >= minimumPotency,
            policy.Last(b => b.MinimumPotency <= potency).TotalBoonAllowance);
    }
}
