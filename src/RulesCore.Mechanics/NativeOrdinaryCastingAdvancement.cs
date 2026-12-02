namespace RulesCore.Mechanics;

/// <summary>Pure resource transition, not an advancement grant. Only the
/// verified ordinary operation may derive the next effective level from actual
/// advancement. The authority must establish a selected balance policy.</summary>
public static class NativeOrdinaryCastingAdvancement
{
    public static NativeOrdinaryCastingResources Project(NativeOrdinaryCastingResources prior,
        int nextEffectiveLevel, NativeOrdinaryAdvancementBalancePolicy? policy)
    {
        ArgumentNullException.ThrowIfNull(prior);
        NativeOrdinaryCastingResources Fail(string status, string reason) =>
            new(status, prior.Profile, nextEffectiveLevel, null, [], null, reason);
        if (policy is not null && !Enum.IsDefined(policy.Value))
            return Fail("invalid", "ordinary-advancement-balance-policy-invalid");
        if (prior.Status != "resolved" || prior.EffectiveLevel <= 0 ||
            nextEffectiveLevel < prior.EffectiveLevel || prior.Resources is null ||
            prior.Resources.Any(x => x is null || x.Current is null) ||
            prior.Resources.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != prior.Resources.Count)
            return Fail("invalid", "ordinary-prior-state-invalid");
        var saved = prior.Resources.ToDictionary(x => x.Id, x => x.Current!.Value, StringComparer.Ordinal);
        var verified = NativeOrdinaryCastingResourceProjection.Project(prior.EffectiveLevel,
            prior.Profile, saved, prior.HighTierMask);
        if (verified.Status != "resolved" || verified.MaximumTier != prior.MaximumTier ||
            !verified.Resources.SequenceEqual(prior.Resources))
            return Fail("invalid", "ordinary-prior-state-inconsistent");
        var next = NativeOrdinaryCastingResourceProjection.Project(nextEffectiveLevel,
            prior.Profile, null);
        if (next.Status != "unresolved" || next.Reason != "ordinary-resource-state-incomplete")
            return Fail("invalid", "ordinary-next-progression-invalid");
        if (verified.Resources.Any(old => !next.Resources.Any(r => r.Id == old.Id)))
            return Fail("unresolved", "ordinary-capacity-reduction-policy-required");
        if (next.Resources.Any(r => r.Maximum !=
                (verified.Resources.SingleOrDefault(old => old.Id == r.Id)?.Maximum ?? 0)) &&
            policy is null)
            return Fail("policy-unresolved", "ordinary-advancement-balance-policy-unselected");
        var balances = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var resource in next.Resources)
        {
            var old = verified.Resources.SingleOrDefault(x => x.Id == resource.Id);
            int current = old?.Current ?? 0;
            int maximum = old?.Maximum ?? 0;
            if (resource.Maximum < maximum)
                return Fail("unresolved", "ordinary-capacity-reduction-policy-required");
            balances.Add(resource.Id, policy == NativeOrdinaryAdvancementBalancePolicy.PreserveExpenditure
                ? current + (resource.Maximum - maximum) : current);
        }
        return NativeOrdinaryCastingResourceProjection.Project(nextEffectiveLevel,
            prior.Profile, balances, prior.HighTierMask);
    }
}
