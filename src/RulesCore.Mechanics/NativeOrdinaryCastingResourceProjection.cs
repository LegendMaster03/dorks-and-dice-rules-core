namespace RulesCore.Mechanics;

public enum NativeOrdinaryCastingProfile { SpellPoints, SpellSlots }

public sealed record NativeOrdinaryCastingResources(
    string Status, NativeOrdinaryCastingProfile Profile, int EffectiveLevel,
    int? MaximumTier, IReadOnlyList<NativeResource> Resources,
    int? HighTierMask, string? Reason = null);

public sealed record NativeCastingResourceMutation(string ResourceId, int Expected, int Next);
public sealed record NativeCastingTierUsageMutation(int ExpectedMask, int NextMask);

/// <summary>Detached arithmetic plan, not an authorization or persistent transaction.</summary>
public sealed record NativeOrdinaryCastingResourcePlan(
    string Status, IReadOnlyList<NativeCastingResourceMutation> Mutations,
    NativeCastingTierUsageMutation? TierUsage = null, string? Reason = null,
    bool PreviewOnly = true);

/// <summary>
/// Exactly one ordinary profile over a resolved standard progression.
/// The owning host supplies the actual selected profile, source-derived
/// effective level, and saved balances. Independent Pact, Origin, item and
/// class-feature resources are outside this calculator. No arbitrary
/// progression, spend, rest, or profile change is authorized by it.
/// </summary>
public static class NativeOrdinaryCastingResourceProjection
{
    public const NativeOrdinaryCastingProfile DefaultForNewProfile =
        NativeOrdinaryCastingProfile.SpellPoints;
    public const string PointsId = "resource.spell-points";
    private const string SlotPrefix = "resource.spell-slot.";

    public static NativeOrdinaryCastingResources Project(
        int effectiveLevel, NativeOrdinaryCastingProfile profile,
        IReadOnlyDictionary<string, int>? savedResources, int? highTierMask = null)
    {
        var progression = NativeStandardSpellResources.Progression(effectiveLevel);
        NativeOrdinaryCastingResources Invalid(string reason) =>
            new("invalid", profile, effectiveLevel, progression?.MaximumTier, [], null, reason);
        if (progression is null || !Enum.IsDefined(profile))
            return Invalid("invalid-standard-progression-or-profile");

        var expected = new Dictionary<string, (int Maximum, int? Tier)>(StringComparer.Ordinal);
        if (effectiveLevel > 0)
        {
            if (profile == NativeOrdinaryCastingProfile.SpellPoints)
                expected.Add(PointsId, (progression.PointMaximum, null));
            else
                for (int i = 0; i < progression.SlotsByTier.Count; i++)
                    expected.Add(SlotPrefix + (i + 1), (progression.SlotsByTier[i], i + 1));
        }

        // Do not silently discard another profile's saved balances. A profile
        // change requires an explicit host migration/full recovery transaction.
        if (savedResources?.Keys.Any(id => IsOrdinary(id) && !expected.ContainsKey(id)) == true)
            return Invalid("ordinary-resource-profile-conflict");
        if (profile == NativeOrdinaryCastingProfile.SpellSlots || effectiveLevel == 0)
        {
            if (highTierMask is not null)
                return Invalid("unexpected-point-tier-history");
        }
        else if (highTierMask is int mask &&
            (mask is < 0 or > 15 || (mask >> Math.Max(0, progression.MaximumTier - 5)) != 0))
            return Invalid("invalid-point-tier-history");

        var resources = new List<NativeResource>();
        bool missing = false;
        foreach (var (id, definition) in expected)
        {
            int? current = null;
            if (savedResources?.TryGetValue(id, out int saved) == true)
            {
                if (saved < 0 || saved > definition.Maximum)
                    return Invalid("ordinary-resource-balance-out-of-range");
                current = saved;
            }
            else missing = true;
            resources.Add(new(id, definition.Maximum, current, "long-rest", definition.Tier));
        }
        if (effectiveLevel > 0 && profile == NativeOrdinaryCastingProfile.SpellPoints &&
            highTierMask is null)
            missing = true;
        return new(missing ? "unresolved" : "resolved", profile, effectiveLevel,
            progression.MaximumTier, resources.AsReadOnly(), highTierMask,
            missing ? "ordinary-resource-state-incomplete" : null);
    }

    /// <summary>
    /// Preview exactly one paid expenditure at its actual authorized tier.
    /// No cantrip, free cast, effective-level modification, or class conversion
    /// is an ordinary paid expenditure by implication.
    /// </summary>
    public static NativeOrdinaryCastingResourcePlan Spend(
        int effectiveLevel, NativeOrdinaryCastingProfile profile,
        IReadOnlyDictionary<string, int>? savedResources, int? highTierMask,
        int actualTier)
    {
        var view = Project(effectiveLevel, profile, savedResources, highTierMask);
        if (view.Status != "resolved") return Fail(view.Status, view.Reason);
        if (actualTier is < 1 or > 9 || actualTier > view.MaximumTier)
            return Fail("ineligible", "ordinary-expenditure-tier-unavailable");
        if (profile == NativeOrdinaryCastingProfile.SpellPoints)
        {
            var resource = view.Resources.Single();
            var spend = NativeStandardSpellResources.SpendPoints(effectiveLevel,
                resource.Current!.Value, highTierMask!.Value, actualTier);
            if (spend.Status != "resolved" || spend.Remaining is null || spend.HighTierMask is null)
                return Fail(spend.Status, spend.Reason);
            return new("resolved", [new(resource.Id, resource.Current.Value, spend.Remaining.Value)],
                spend.HighTierMask.Value != highTierMask.Value
                    ? new(highTierMask.Value, spend.HighTierMask.Value) : null);
        }
        var slot = view.Resources.Single(resource => resource.SpellLevel == actualTier);
        var change = NativeResourceResolution.Spend(slot, slot.Current!.Value, 1);
        if (change.Status != "resolved" || change.Current is null)
            return Fail(change.Status, "ordinary-slot-unavailable");
        return new("resolved", [new(slot.Id, slot.Current.Value, change.Current.Value)]);
    }

    /// <summary>
    /// Compose only inside an independently verified completed-rest plan.
    /// Does not initialize missing balances, recover independent pools, prove
    /// rest completion, or perform a profile migration. The owning host must
    /// compare the entire saved revision and event identity before committing.
    /// </summary>
    public static NativeOrdinaryCastingResourcePlan Recover(
        int effectiveLevel, NativeOrdinaryCastingProfile profile,
        IReadOnlyDictionary<string, int>? savedResources, int? highTierMask,
        NativeRecoveryEvent rest)
    {
        if (!Enum.IsDefined(rest)) return Fail("invalid", "invalid-recovery-event");
        var view = Project(effectiveLevel, profile, savedResources, highTierMask);
        if (view.Status != "resolved") return Fail(view.Status, view.Reason);
        var changes = new List<NativeCastingResourceMutation>();
        foreach (var resource in view.Resources)
        {
            var next = NativeResourceResolution.Recover(resource, resource.Current!.Value, rest);
            if (next.Status != "resolved" || next.Current is null)
                return Fail("unresolved", "ordinary-resource-recovery-unresolved");
            if (resource.Current.Value != next.Current.Value)
                changes.Add(new(resource.Id, resource.Current.Value, next.Current.Value));
        }
        return new("resolved", changes.AsReadOnly(),
            rest == NativeRecoveryEvent.LongRest && highTierMask is > 0
                ? new(highTierMask.Value, 0) : null);
    }

    private static bool IsOrdinary(string id) =>
        id == PointsId || id.StartsWith(SlotPrefix, StringComparison.Ordinal);
    private static NativeOrdinaryCastingResourcePlan Fail(string status, string? reason) =>
        new(status, [], Reason: reason);
}
