namespace RulesCore.Mechanics;

/// <summary>
/// Stateless arithmetic preview. The consumer must verify which source grants
/// and non-bypassed Damage Reduction entries apply and that damage is authorized.
/// </summary>
public sealed record NativeCombatDamageRequest(
    string RulesetId,
    string Fingerprint,
    int IncomingDamage,
    int DamageModificationPercent = 0,
    IReadOnlyList<int>? ApplicableDamageReduction = null,
    int? CurrentHitPoints = null,
    int? MaximumHitPoints = null);

public sealed record NativeCombatDamageResult(
    string Status,
    int? ModifiedDamage = null,
    int? AppliedDamageReduction = null,
    int? FinalDamage = null,
    int? ProposedHitPoints = null,
    bool? AtZeroHitPoints = null,
    string? Reason = null);

/// <summary>
/// Implements only the approved ordering: percentage change, then summed flat
/// DR, then a nonnegative damage floor. Percentage modification uses integer
/// division after multiplication, discarding the nonnegative remainder.
/// </summary>
public static class NativeCombatDamageResolver
{
    public static NativeCombatDamageResult Resolve(NativeCombatDamageRequest? request)
    {
        if (request is null || request.IncomingDamage < 0 ||
            request.DamageModificationPercent is < -100 or > 100 ||
            (request.ApplicableDamageReduction?.Count ?? 0) > 100 ||
            (request.ApplicableDamageReduction?.Any(v => v < 0) ?? false) ||
            request.CurrentHitPoints.HasValue != request.MaximumHitPoints.HasValue ||
            request.CurrentHitPoints is < 0 || request.MaximumHitPoints is < 0 ||
            (request.CurrentHitPoints.HasValue &&
             request.CurrentHitPoints > request.MaximumHitPoints))
            return new("invalid-input", Reason: "Invalid damage or HP input.");

        // Use 64-bit intermediates before narrowing the approved integer result.
        var numerator = (long)request.IncomingDamage *
            (100 - request.DamageModificationPercent);
        var scaled = numerator / 100;
        if (scaled > int.MaxValue)
            return new("invalid-input", Reason: "Modified damage exceeds integer limits.");

        var totalReduction = request.ApplicableDamageReduction is null
            ? 0L
            : request.ApplicableDamageReduction.Sum(x => (long)x);
        var appliedReduction = Math.Min(scaled, totalReduction);
        var final = (int)(scaled - appliedReduction);
        int? proposedHp = request.CurrentHitPoints is int hp
            ? Math.Max(0, hp - final)
            : null;
        return new("resolved",
            ModifiedDamage: (int)scaled,
            AppliedDamageReduction: (int)appliedReduction,
            FinalDamage: final,
            ProposedHitPoints: proposedHp,
            AtZeroHitPoints: proposedHp.HasValue ? proposedHp.Value == 0 : null);
    }
}


/// <summary>One already source-filtered damage type within a single event.
/// Contributions retain signed static modifiers until the group is combined.
/// Resistance/vulnerability lists exclude bypassed grants. A source-defined
/// cumulative percentage is supplied only when the owner verifies the exception.
/// Scoped reductions exclude the separately settled defensive Reaction grant.</summary>
public sealed record NativeCombatDamageGroup(string DamageTypeId,
    IReadOnlyList<int> Contributions, IReadOnlyList<int>? Resistances = null,
    IReadOnlyList<int>? Vulnerabilities = null, bool Immune = false,
    IReadOnlyList<int>? TypeDamageReduction = null, IReadOnlyList<int>? ScopedDamageReduction = null,
    int? SourceDefinedPercentage = null);

public sealed record NativeCombatDamageGroupResult(string DamageTypeId, int IncomingDamage,
    int EffectivePercentage, int ModifiedDamage, int TypeReduction, int ScopedReduction,
    int RemainingDamage);

public sealed record NativeGroupedCombatDamageResult(string Status,
    IReadOnlyList<NativeCombatDamageGroupResult>? Groups = null,
    int? IncomingDamage = null, int? ModifiedDamage = null, int? GeneralReduction = null,
    int? FinalDamage = null, string? Reason = null);

/// <summary>Pure arithmetic for a single event, not source or damage authority.</summary>
public static class NativeGroupedCombatDamage
{
    // Applied only after the actual source owner has authorized a
    // non-stacking resistance reduction for this damage instance.
    // Preserve absolute immunity, vulnerability and every flat reduction.
    // A precombined signed percentage cannot reveal the original resistance.
    internal static NativeCombatDamageGroup? ReduceResistance(NativeCombatDamageGroup group,
        string type, int points)
    {
        if (group is null || points is < 1 or > 100) return null;
        if (group.DamageTypeId != type) return group;
        if (group.Resistances is { } resistances &&
            (resistances.Count > 100 || resistances.Any(r => r is < 0 or > 100)))
            return null;
        if (group.Immune || group.Resistances?.Contains(100) == true ||
            group.SourceDefinedPercentage == 100)
            return group with { Immune = true };
        if (group.SourceDefinedPercentage is not null) return null;
        return group with
        {
            Resistances = (group.Resistances ?? []).Select(r => Math.Max(0, r - points)).ToArray()
        };
    }

    public static NativeGroupedCombatDamageResult Resolve(IReadOnlyList<NativeCombatDamageGroup>? groups,
        IReadOnlyList<int>? generalReduction = null, string? defensiveGroupId = null,
        int defensiveReduction = 0)
    {
        static NativeGroupedCombatDamageResult Fail(string reason) => new("invalid-input", Reason: reason);
        static bool ValidId(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;
        static bool ValidValues(IReadOnlyList<int>? values, int max = int.MaxValue) =>
            values is null || values.Count <= 100 && values.All(x => x >= 0 && x <= max);
        static long Sum(IReadOnlyList<int>? values) => values?.Sum(x => (long)x) ?? 0;
        if (groups is null || groups.Count > 100 || !ValidValues(generalReduction) ||
            defensiveReduction < 0 || (defensiveGroupId is null && defensiveReduction != 0) ||
            (defensiveGroupId is not null && !ValidId(defensiveGroupId)))
            return Fail("Invalid grouped damage or reduction.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var results = new List<NativeCombatDamageGroupResult>();
        long incomingTotal = 0, modifiedTotal = 0, remainingTotal = 0;
        foreach (var group in groups)
        {
            if (group is null || !ValidId(group.DamageTypeId) || !seen.Add(group.DamageTypeId) ||
                group.Contributions is null || group.Contributions.Count is < 1 or > 100 ||
                !ValidValues(group.Resistances, 100) || !ValidValues(group.Vulnerabilities, 100) ||
                !ValidValues(group.TypeDamageReduction) || !ValidValues(group.ScopedDamageReduction) ||
                group.SourceDefinedPercentage is < -100 or > 100)
                return Fail("Each damage type requires a distinct valid group with exact contributions.");
            long incoming = Math.Max(0L, Sum(group.Contributions));
            int percentage = group.Immune ? 100 : group.SourceDefinedPercentage ??
                ((group.Resistances?.DefaultIfEmpty(0).Max() ?? 0) -
                 (group.Vulnerabilities?.DefaultIfEmpty(0).Max() ?? 0));
            long modified = incoming * (100 - percentage) / 100;
            long typeReduction = Math.Min(modified, Sum(group.TypeDamageReduction));
            long scopedReduction = Math.Min(modified - typeReduction, Sum(group.ScopedDamageReduction) +
                (group.DamageTypeId == defensiveGroupId ? defensiveReduction : 0));
            long remaining = modified - typeReduction - scopedReduction;
            incomingTotal += incoming;
            modifiedTotal += modified;
            remainingTotal += remaining;
            if (incomingTotal > int.MaxValue || modifiedTotal > int.MaxValue)
                return Fail("Grouped damage exceeds the supported integer range.");
            results.Add(new(group.DamageTypeId, (int)incoming, percentage, (int)modified,
                (int)typeReduction, (int)scopedReduction, (int)remaining));
        }
        if (defensiveGroupId is not null && !seen.Contains(defensiveGroupId))
            return Fail("The settled defense must identify an applicable damage group.");
        long general = Math.Min(remainingTotal, Sum(generalReduction));
        return new("resolved", results.AsReadOnly(), (int)incomingTotal, (int)modifiedTotal,
            (int)general, (int)(remainingTotal - general));
    }
}
