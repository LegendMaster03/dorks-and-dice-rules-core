namespace RulesCore.Mechanics;

/// <summary>Caller-verified cumulative contribution, not an earned grant.</summary>
public sealed record NativeProficiencyContribution(string SourceId, int Points);

public sealed record NativeProficiencyPlaytestRequest(
    string RulesetId, string Fingerprint, string PolicyId,
    IReadOnlyList<NativeProficiencyContribution>? Contributions);

public sealed record NativeProficiencyPlaytestResult(
    string Status, int? TotalPoints = null, int? BaseAttackBonus = null,
    int? ProficiencyModifier = null, int? ProficientAttackContribution = null,
    int? NonproficientAttackContribution = null, int? PointsTowardNextBab = null,
    int? PointsTowardNextProficiency = null, string? Reason = null);

/// <summary>Opt-in arithmetic only. No class grants, authorization or mutation.</summary>
public static class NativeProficiencyPlaytest
{
    public const string PolicyId = "four-point-v1";
    public const int PointsPerBab = 4;
    public const int PointsPerProficiencyIncrease = 12;
    public const int StartingProficiencyModifier = 2;

    public static NativeProficiencyPlaytestResult Resolve(
        string? policyId, IReadOnlyList<NativeProficiencyContribution>? contributions)
    {
        if (policyId != PolicyId)
            return Invalid("An explicit supported playtest policy is required.");
        if (contributions is null || contributions.Count > 1000)
            return Invalid("A bounded contribution list is required.");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        long total = 0;
        foreach (var contribution in contributions)
        {
            if (contribution is null || string.IsNullOrWhiteSpace(contribution.SourceId)
                || contribution.SourceId.Length > 321
                || contribution.SourceId != contribution.SourceId.Trim()
                || contribution.Points < 0 || !seen.Add(contribution.SourceId))
                return Invalid("Each contribution needs a distinct source ID and nonnegative points.");
            total += contribution.Points;
            if (total > int.MaxValue)
                return Invalid("Total progression exceeds the supported numeric range.");
        }

        var points = (int)total;
        var bab = points / PointsPerBab;
        var proficiency = StartingProficiencyModifier + points / PointsPerProficiencyIncrease;
        return new("resolved", points, bab, proficiency, bab, bab - proficiency,
            points % PointsPerBab, points % PointsPerProficiencyIncrease);
    }

    private static NativeProficiencyPlaytestResult Invalid(string reason) =>
        new("invalid-input", Reason: reason);
}
