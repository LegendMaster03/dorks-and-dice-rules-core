using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Procedure-selected attendance policy. A handoff between eligible
/// performers can satisfy a continuous requirement unless the procedure
/// selects an exact actor (or cohort) for the entire interval.</summary>
public sealed record NativeCraftingRecipeAttendancePolicy(string Role,
    int MinimumConcurrentParticipants = 1, bool RequireContinuous = false,
    string? ContributionKey = null);

public sealed record NativeCraftingRecipeAttendanceActor(string CharacterId, string OccurrenceId);

/// <summary>Half-open intervals in the procedure's explicitly chosen game-time
/// unit. Presence and credited active work are distinct. An empty list is
/// verified absence only when independently certified as complete.</summary>
public sealed record NativeCraftingRecipeAttendanceSlice(long Start, long End, bool ActiveLabor);
public sealed record NativeCraftingRecipeAttendanceEvidence(
    IReadOnlyList<NativeCraftingRecipeAttendanceSlice> Slices);

public sealed record NativeCraftingRecipeAttendanceResult(NativeCraftingPlanStatus Status,
    NativeCraftingWorkResult? Work, bool? ContinuousCoverage,
    IReadOnlyList<NativeCraftingInput> RequiredInputs, string? Issue = null);

/// <summary>Opt-in coverage and labor resolution for a single already verified
/// game-time window. The procedure obtains that window independently, owns
/// its persisted cursor, decides who is qualified and what to do on failure.
/// No clock or attendance ledger is introduced.</summary>
public static class NativeCraftingRecipeAttendance
{
    public static NativeCraftingRecipeAttendanceResult Inspect(NativeCraftingScope scope,
        NativeCraftingRecipeAttendancePolicy policy, NativeCraftingWorkTarget target,
        NativeCraftingWorkAmount previous, long start, long end, long? previousEnd,
        string inputKey, string stageId, IReadOnlyList<NativeCraftingRecipeAttendanceActor> actors) =>
        Evaluate(scope, policy, target, previous, start, end, previousEnd, inputKey, stageId, actors, true);

    public static NativeCraftingRecipeAttendanceResult Claim(NativeCraftingScope scope,
        NativeCraftingRecipeAttendancePolicy policy, NativeCraftingWorkTarget target,
        NativeCraftingWorkAmount previous, long start, long end, long? previousEnd,
        string inputKey, string stageId, IReadOnlyList<NativeCraftingRecipeAttendanceActor> actors) =>
        Evaluate(scope, policy, target, previous, start, end, previousEnd, inputKey, stageId, actors, false);

    public static bool ValidPolicy(NativeCraftingRecipeAttendancePolicy? policy) =>
        policy is not null && Id(policy.Role) && policy.MinimumConcurrentParticipants is >= 1 and <= 128 &&
        (policy.ContributionKey is null || Id(policy.ContributionKey));

    private static NativeCraftingRecipeAttendanceResult Evaluate(NativeCraftingScope scope,
        NativeCraftingRecipeAttendancePolicy policy, NativeCraftingWorkTarget target,
        NativeCraftingWorkAmount previous, long start, long end, long? previousEnd,
        string inputKey, string stageId, IReadOnlyList<NativeCraftingRecipeAttendanceActor> actors,
        bool planning)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(actors);
        NativeCraftingRecipeAttendanceResult Fail(string issue) =>
            new(NativeCraftingPlanStatus.Unresolved, null, null, [], issue);
        if (!ValidPolicy(policy) || start < 0 || end <= start || !Id(inputKey) || !Id(stageId) ||
            (previousEnd is null && (previous.ActiveLabor != 0 || previous.Elapsed != 0)) ||
            (previousEnd is long cursor && (cursor < 0 || start < cursor ||
                (policy.RequireContinuous && start != cursor))) ||
            actors.Count > 128)
            return Fail("invalid-or-discontinuous-work-window");

        var roleMembers = scope.ParticipantsForRole(policy.Role).Select(p => p.CharacterId)
            .ToHashSet(StringComparer.Ordinal);
        var actorIds = new HashSet<string>(StringComparer.Ordinal);
        var occurrences = new HashSet<string>(StringComparer.Ordinal);
        if (actors.Any(a => a is null || !Id(a.CharacterId) || !Id(a.OccurrenceId) ||
            !actorIds.Add(a.CharacterId) || !occurrences.Add(a.OccurrenceId) ||
            !roleMembers.Contains(a.CharacterId) ||
            (policy.ContributionKey is { } key && !scope.Contributors(key)
                .Any(c => c.Role == policy.Role && c.CharacterId == a.CharacterId))))
            return Fail("attendance-actor-not-authorized");

        // A caller supplies the complete selected cohort, including participants
        // with no presence. Missing evidence cannot prove continuous coverage
        // or confirmed absence. Never accept an existing mismatched occurrence
        // as a request for new evidence.
        var context = JsonSerializer.SerializeToElement(new { stage = stageId, start, end });
        var pending = new List<NativeCraftingInput>();
        var slices = new List<(string Actor, NativeCraftingRecipeAttendanceSlice Slice)>();
        foreach (var actor in actors)
        {
            var binding = new NativeCraftingInputBinding(policy.Role, actor.CharacterId,
                policy.ContributionKey, new(MechanicalContext: context));
            var evidence = planning ? scope.InspectInput(inputKey, actor.OccurrenceId, binding) :
                scope.GetInput(inputKey, actor.OccurrenceId, binding);
            if (evidence is null)
            {
                if (scope.IsInputOccurrenceCommitted(inputKey, actor.OccurrenceId) ||
                    scope.InputOccurrences(inputKey).Any(i => i.OccurrenceId == actor.OccurrenceId))
                    return Fail("attendance-evidence-invalid-or-replayed");
                pending.Add(new(inputKey, "attendance", OccurrenceId: actor.OccurrenceId, Binding: binding));
                continue;
            }
            if (evidence.Origin != NativeCraftingInputOrigin.VerifiedEvent ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeAttendanceEvidence>(
                    evidence.Value, out var attendance) || attendance!.Slices is null ||
                attendance.Slices.Count > 128 ||
                attendance.Slices.Any(s => s is null || s.Start < start || s.End > end || s.Start >= s.End))
                return Fail("invalid-attendance-evidence");

            long last = start;
            foreach (var slice in attendance.Slices.OrderBy(s => s.Start))
            {
                if (slice.Start < last) return Fail("overlapping-actor-attendance");
                last = slice.End;
                slices.Add((actor.CharacterId, slice));
            }
        }
        if (pending.Count != 0)
            return new(NativeCraftingPlanStatus.NeedsInput, null, null, pending.ToArray());

        // Calculate only intervals satisfying the minimum simultaneous presence.
        // Active labor belongs to each distinct actor and only accrues inside
        // those eligible intervals. Presence alone never grants labor.
        var boundaries = slices.SelectMany(s => new[] {
            (Time: s.Slice.Start, s.Actor, s.Slice.ActiveLabor, Enter: true),
            (Time: s.Slice.End, s.Actor, s.Slice.ActiveLabor, Enter: false)
        }).GroupBy(e => e.Time).OrderBy(g => g.Key);
        long covered = 0, position = start;
        int present = 0;
        var activeActors = new HashSet<string>(StringComparer.Ordinal);
        var labor = actors.ToDictionary(a => a.CharacterId, _ => 0L, StringComparer.Ordinal);
        foreach (var boundary in boundaries)
        {
            long duration = boundary.Key - position;
            if (present >= policy.MinimumConcurrentParticipants)
            {
                covered += duration;
                foreach (var actor in activeActors) labor[actor] += duration;
            }
            // Half-open intervals: departures precede arrivals at a shared
            // boundary, including adjacent slices by the same performer.
            foreach (var entry in boundary.Where(e => !e.Enter))
            {
                present--;
                if (entry.ActiveLabor) activeActors.Remove(entry.Actor);
            }
            foreach (var entry in boundary.Where(e => e.Enter))
            {
                present++;
                if (entry.ActiveLabor) activeActors.Add(entry.Actor);
            }
            position = boundary.Key;
        }
        bool continuous = covered == end - start;
        if (policy.RequireContinuous && !continuous)
            return new(NativeCraftingPlanStatus.Resolved, null, false, [], "continuous-attendance-unmet");

        // Unattended elapsed is an explicit independent target. It never
        // multiplies by headcount or grants labor outside eligible coverage.
        var work = NativeCraftingRecipeStages.Advance(target, previous, end - start, covered,
            labor.Values.ToArray());
        return work.Resolved ? new(NativeCraftingPlanStatus.Resolved, work, continuous, []) :
            Fail(work.Issue ?? "work-unresolved");
    }

    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 200;
}
