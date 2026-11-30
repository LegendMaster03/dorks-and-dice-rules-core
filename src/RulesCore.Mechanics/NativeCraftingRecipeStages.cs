namespace RulesCore.Mechanics;

/// <summary>Optional stage dependency metadata. The handler binds its own
/// stage requirements and check occurrences through Foundation v7.</summary>
public sealed record NativeCraftingRecipeStage(string Id, IReadOnlyList<string> Dependencies);

public sealed record NativeCraftingStageAvailability(
    bool Resolved, IReadOnlyList<string> Ready, IReadOnlyList<string> Issues);

/// <summary>Independent labor and elapsed targets in units chosen explicitly
/// by the calling procedure. No calendar or persistent schema is imposed.</summary>
public sealed record NativeCraftingWorkTarget(long ActiveLabor, long Elapsed,
    bool AllowsUnattendedElapsed = false, bool AllowsCombinedLabor = false);

public sealed record NativeCraftingWorkAmount(long ActiveLabor, long Elapsed);

public sealed record NativeCraftingWorkResult(
    bool Resolved, NativeCraftingWorkAmount? Amount, bool TargetsMet, string? Issue = null);

public static class NativeCraftingRecipeStages
{
    /// <summary>Read-only dependency readiness, not a qualification or success
    /// decision. Empty graph is valid for an ordinary unstaged recipe. Completed
    /// stages come from the handler's independently verified progress.</summary>
    public static NativeCraftingStageAvailability Ready(
        IReadOnlyList<NativeCraftingRecipeStage> stages, IReadOnlyCollection<string> completed)
    {
        ArgumentNullException.ThrowIfNull(stages);
        ArgumentNullException.ThrowIfNull(completed);
        NativeCraftingStageAvailability Fail(string issue) => new(false, [], [issue]);
        if (stages.Count > 100 || completed.Count > 100)
            return Fail("recipe-stage-limit");
        var byId = new Dictionary<string, NativeCraftingRecipeStage>(StringComparer.Ordinal);
        foreach (var stage in stages)
            if (stage is null || !ValidId(stage.Id) || stage.Dependencies is null ||
                stage.Dependencies.Count > 100 || !byId.TryAdd(stage.Id, stage))
                return Fail("invalid-recipe-stage");
        var done = new HashSet<string>(StringComparer.Ordinal);
        if (completed.Any(id => !ValidId(id) || !byId.ContainsKey(id) || !done.Add(id)))
            return Fail("invalid-completed-stage");
        foreach (var stage in stages)
        {
            if (stage.Dependencies.Any(id => !ValidId(id) || id == stage.Id || !byId.ContainsKey(id)) ||
                stage.Dependencies.Distinct(StringComparer.Ordinal).Count() != stage.Dependencies.Count)
                return Fail("invalid-recipe-stage-dependency");
            if (done.Contains(stage.Id) && stage.Dependencies.Any(id => !done.Contains(id)))
                return Fail("completed-stage-has-unfinished-dependency");
        }
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var active = new HashSet<string>(StringComparer.Ordinal);
        bool Visit(string id)
        {
            if (visited.Contains(id)) return true;
            if (!active.Add(id)) return false;
            if (!byId[id].Dependencies.All(Visit)) return false;
            active.Remove(id);
            visited.Add(id);
            return true;
        }
        if (!byId.Keys.All(Visit)) return Fail("cyclic-recipe-stage-dependency");
        return new(true, stages.Where(s => !done.Contains(s.Id) &&
            s.Dependencies.All(done.Contains)).Select(s => s.Id).ToArray(), []);
    }

    /// <summary>Accumulate independently verified, nonoverlapping labor and
    /// elapsed intervals. Pass one credited amount per qualified contributor,
    /// after resolving role and contribution authorization. Elapsed is never
    /// multiplied by participant count. If unattended time is disallowed,
    /// elapsed credit is limited to independently verified attended duration.
    /// No completion or expenditure follows from meeting the numeric targets.</summary>
    public static NativeCraftingWorkResult Advance(NativeCraftingWorkTarget target,
        NativeCraftingWorkAmount previous, long elapsed, long attendedElapsed,
        IReadOnlyList<long> verifiedContributorLabor)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(verifiedContributorLabor);
        NativeCraftingWorkResult Fail(string issue) => new(false, null, false, issue);
        if (target.ActiveLabor < 0 || target.Elapsed < 0 || previous.ActiveLabor < 0 ||
            previous.Elapsed < 0 || previous.ActiveLabor > target.ActiveLabor ||
            previous.Elapsed > target.Elapsed || elapsed < 0 || attendedElapsed < 0 ||
            attendedElapsed > elapsed || verifiedContributorLabor.Count > 128 ||
            verifiedContributorLabor.Any(labor => labor < 0 || labor > attendedElapsed))
            return Fail("invalid-recipe-work-interval");
        if (!target.AllowsCombinedLabor && verifiedContributorLabor.Count(l => l > 0) > 1)
            return Fail("combined-labor-not-permitted");
        var laborRemaining = target.ActiveLabor - previous.ActiveLabor;
        foreach (var contribution in verifiedContributorLabor)
            laborRemaining -= Math.Min(laborRemaining, contribution);
        var elapsedRemaining = target.Elapsed - previous.Elapsed;
        elapsedRemaining -= Math.Min(elapsedRemaining,
            target.AllowsUnattendedElapsed ? elapsed : attendedElapsed);
        return new(true, new(target.ActiveLabor - laborRemaining, target.Elapsed - elapsedRemaining),
            laborRemaining == 0 && elapsedRemaining == 0);
    }

    private static bool ValidId(string? id) =>
        !string.IsNullOrWhiteSpace(id) && id.Length <= 160;
}
