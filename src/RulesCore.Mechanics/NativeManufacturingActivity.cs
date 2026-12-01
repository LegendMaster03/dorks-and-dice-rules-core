using System.Security.Cryptography;
using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Authority-verified game-time window for one selected ready stage.
/// Units are the exact authored recipe's game-time units, not wall-clock time.</summary>
public sealed record NativeManufacturingWorkWindow(string StageId, long Start, long End,
    IReadOnlyList<string>? Cohort = null);
public sealed record NativeManufacturingStageAllocations(
    IReadOnlyList<NativeCraftingMaterialAllocation> Materials,
    IReadOnlyList<NativeCraftingRecipePoolAllocation> Pools);
/// <summary>Explicit recurring pool cost per stage operating period, counted
/// from each attempt's accumulated verified work-window duration. Idle gaps
/// do not count. The author chooses started or completed period billing.</summary>
public sealed record NativeManufacturingPeriodCost(string StageId, long PeriodDuration,
    bool ChargeStartedPeriod, NativeCraftingRecipePoolRequirement Cost);
public sealed record NativeManufacturingStageProgress(string StageId, NativeCraftingWorkAmount Work,
    long? LastEnd, bool Completed, long OperatingDuration = 0);
public sealed record NativeManufacturingWorkReservation(string StageId, string CharacterId, long Start, long End);
public sealed record NativeManufacturingProgress(long? LastEnd, IReadOnlyList<NativeManufacturingStageProgress> Stages,
    long? FirstStart = null, IReadOnlyList<NativeManufacturingWorkReservation>? Reservations = null);
/// <summary>Parent-owned progress, never an independent activity or client
/// request. Parent persists this envelope atomically with the root ledger.</summary>
public sealed record NativeManufacturingComposedState(string ActivityId, string InvocationId,
    NativeCraftingReference Recipe, string Fingerprint, long RootRevision, int SchemaVersion,
    string Lifecycle, NativeManufacturingProgress? Progress)
{
    public static NativeManufacturingComposedState Begin(string activityId, string invocationId,
        NativeCraftingReference recipe, string fingerprint, long rootRevision = -1) =>
        new(activityId, invocationId, recipe, fingerprint, rootRevision, 3, "new", null);
}
/// <summary>Exact authored disposition of intermediate definitions on
/// abandonment. Unlisted stock prevents abandonment; completed public awards
/// and previously consumed inputs are untouched.</summary>
public sealed record NativeManufacturingAbandonmentPolicy(
    IReadOnlyList<NativeCraftingReference> Preserve, IReadOnlyList<NativeCraftingReference> Destroy);

/// <summary>Root-owned staged Manufacturing. Foundation supplies revisions,
/// exclusive input events, requirement receipts, intermediate stock and the
/// atomic plan. No parallel time engine or inventory is introduced.</summary>
internal static class NativeManufacturingActivity
{
    internal const string WindowKey = "manufacturing-work-window";
    internal const string AttendanceKey = "manufacturing-attendance";
    internal const string AllocationKey = "manufacturing-stage-allocations";
    internal const string AbandonKey = "manufacturing-abandonment";
    private const int SchemaVersion = 3;
    internal static IReadOnlyDictionary<string, IReadOnlyList<NativeCraftingParameterRule>> FailureMechanics { get; } =
        new Dictionary<string, IReadOnlyList<NativeCraftingParameterRule>> { ["terminate"] = [], ["restart-stage"] = [] };
    internal static IReadOnlyDictionary<string, IReadOnlyList<NativeCraftingParameterRule>> RetryMechanics { get; } =
        new Dictionary<string, IReadOnlyList<NativeCraftingParameterRule>> { ["fresh-attempt"] = [] };
    private static readonly NativeCraftingWorkAmount Zero = new(0, 0);
    internal static IReadOnlyDictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>> RequirementPhases { get; } =
        new[] { "competency", "skill-proficiency", "tool", "equipment", "facility", "verified-fact" }
            .ToDictionary(k => k, _ => (IReadOnlySet<NativeCraftingRequirementPhase>)new HashSet<NativeCraftingRequirementPhase> {
                NativeCraftingRequirementPhase.Execution, NativeCraftingRequirementPhase.Stage, NativeCraftingRequirementPhase.Completion
            }, StringComparer.Ordinal);

    internal static bool ValidStages(NativeCraftingScope scope, NativeCraftingRecipeStageDefinition[] stages,
        bool partialBatches, NativeCraftingRecipePoolRequirement[] sessionPools, NativeManufacturingPeriodCost[] periodPools)
    {
        var child = scope.Invocation.Id != "root";
        // A child produces only provisional stock. Foundation publishes it
        // through a root transfer, never a second activity or child award.
        if (stages.Length == 0 || (child && (partialBatches || stages.Any(s =>
            s.Products?.Any(p => p.Kind != NativeCraftingProductKind.Intermediate) == true))) ||
            stages.Any(s => (s.Checks is not { Count: > 0 } && (s.Failure is not null || s.Retry is not null)) ||
                ((s.Failure?.Key == "restart-stage") != (s.Retry?.Key == "fresh-attempt")) ||
                (s.Work is null && s.Attendance is not null) ||
                (s.Work is { } w && (w.ActiveLabor == 0 && w.Elapsed == 0 || s.Attendance is null)) ||
                s.Products?.Any(p => p.Kind == NativeCraftingProductKind.Recovery ||
                    p.RecoverySourceId is not null) == true ||
                (s.Pools ?? []).Any(p => sessionPools.Any(sp => sp.Id == p.Id))))
            return false;
        if (periodPools.Any(p => !stages.Any(s => s.Id == p.StageId && s.Work is not null) ||
                sessionPools.Any(c => c.Id == p.Cost.Id) ||
                stages.Single(s => s.Id == p.StageId).Pools?.Any(c => c.Id == p.Cost.Id) == true))
            return false;
        var ids = stages.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        if (scope.Requirements.Any(r =>
            (r.Phase is NativeCraftingRequirementPhase.Stage or NativeCraftingRequirementPhase.Execution &&
                r.PhaseKey is not null && !ids.Contains(r.PhaseKey)) ||
            (r.Phase == NativeCraftingRequirementPhase.Completion &&
                (r.PhaseKey is not null || r.CompletionBoundary == (child ? NativeCraftingCompletionKind.Activity : NativeCraftingCompletionKind.Invocation) ||
                    (r.CompletionBoundary == NativeCraftingCompletionKind.Batch && !partialBatches)))))
            return false;
        return true;
    }

    internal static bool ValidPeriodCosts(NativeManufacturingPeriodCost[] costs, NativeCraftingRecipeDefinitionPolicy policy) =>
        costs.Length <= 128 && costs.All(c => c is not null && NativeCraftingQuirks.Id(c.StageId) &&
            c.PeriodDuration > 0 && c.Cost is not null && c.Cost.Spell is null) &&
        policy.ValidatePools(costs.Select(c => c.Cost).ToArray());

    private sealed record WorkPlan(NativeCraftingPlanStatus Status, string Issue,
        NativeManufacturingProgress? Progress = null, NativeCraftingRecipeStageDefinition? Stage = null,
        NativeManufacturingWorkWindow? Window = null, string? WindowEvent = null,
        bool StageCompleted = false, bool ActivityCompleted = false,
        NativeCraftingCompletionKind Boundary = NativeCraftingCompletionKind.Operation,
        IReadOnlyList<NativeCraftingInput>? Inputs = null, bool Catastrophic = false, bool Retry = false);

    internal static bool ValidComposedState(NativeManufacturingComposedState state) =>
        NativeCraftingQuirks.Id(state.ActivityId) && NativeCraftingQuirks.Id(state.InvocationId) &&
        state.InvocationId != "root" && NativeCraftingQuirks.ValidReference(state.Recipe) &&
        NativeCraftingQuirks.Id(state.Fingerprint) && state.RootRevision >= -1 &&
        state.SchemaVersion == SchemaVersion &&
        (state.Lifecycle == "new" ? state.Progress is null :
            state.Lifecycle is "working" or "completed" or "failed" && state.Progress is not null);

    internal static bool TryComposedState(NativeCraftingScope scope, out NativeManufacturingComposedState? state)
    {
        state = null;
        if (scope.Invocation.Id == "root" || scope.Context.ActivityId is null ||
            scope.Configuration?.TryGetValue("composed-state", out var value) != true ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingComposedState>(value, out var parsed) ||
            parsed is null || !ValidComposedState(parsed) ||
            parsed.ActivityId != scope.Context.ActivityId || parsed.InvocationId != scope.Invocation.Id ||
            parsed.Recipe != scope.Recipe?.Reference || parsed.Fingerprint != scope.Context.Fingerprint ||
            parsed.RootRevision != (scope.Context.Activity?.Revision ?? -1) ||
            parsed.Lifecycle is "completed" or "failed" ||
            parsed.Lifecycle == "new" && (scope.CommittedRequirements.Count != 0 ||
                scope.Intermediates.Any(i => i.InvocationId == scope.Invocation.Id)))
            return false;
        state = parsed;
        return true;
    }

    private static NativeManufacturingProgress? ReadProgress(NativeCraftingScope scope,
        NativeCraftingRecipeStageDefinition[] stages)
    {
        var previous = scope.Context.Activity;
        NativeManufacturingProgress? saved = null;
        if (scope.Invocation.Id != "root")
        {
            if (!TryComposedState(scope, out var child) || child is null) return null;
            if (child.Lifecycle == "working") saved = child.Progress;
        }
        else if (previous is not null)
        {
            if (previous.Lifecycle != "working" || previous.SchemaVersion != SchemaVersion ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingProgress>(previous.Progress, out saved) ||
                saved is null) return null;
        }
        NativeManufacturingProgress progress = new(null, []);
        if (saved is not null)
        {
            if ( saved.Stages is null || saved.LastEnd is null or < 0 ||
                saved.FirstStart is null or < 0 || saved.FirstStart > saved.LastEnd || saved.Reservations is null ||
                saved.Reservations.Count > 256 || saved.Reservations.Any(r => r is null ||
                    !NativeCraftingQuirks.Id(r.CharacterId) || r.Start < saved.FirstStart || r.End <= r.Start ||
                    r.End > saved.LastEnd || !stages.Any(s => s.Id == r.StageId && s.Work is not null)) ||
                saved.Reservations.GroupBy(r => r.CharacterId, StringComparer.Ordinal).Any(g =>
                    g.OrderBy(r => r.Start).Zip(g.OrderBy(r => r.Start).Skip(1), (a, b) => a.End > b.Start).Any(overlap => overlap)) ||
                saved.Stages.Count > stages.Length ||
                saved.Stages.Any(p => p is null || p.Work is null || p.LastEnd is null or < 0 ||
                    p.LastEnd > saved.LastEnd || p.OperatingDuration < 0 || p.OperatingDuration > p.LastEnd ||
                    p.Work.Elapsed > p.OperatingDuration || !stages.Any(s => s.Id == p.StageId)) ||
                saved.Stages.Select(p => p.StageId).Distinct(StringComparer.Ordinal).Count() != saved.Stages.Count)
                return null;
            progress = saved;
            foreach (var p in progress.Stages)
            {
                var stage = stages.Single(s => s.Id == p.StageId);
                var savedTarget = stage.Work ?? new NativeCraftingWorkTarget(0, 0);
                if (p.Work.ActiveLabor < 0 || p.Work.Elapsed < 0 ||
                    p.Work.ActiveLabor > savedTarget.ActiveLabor || p.Work.Elapsed > savedTarget.Elapsed ||
                    (p.Completed != (p.Work.ActiveLabor == savedTarget.ActiveLabor && p.Work.Elapsed == savedTarget.Elapsed) &&
                        !(stage.Work is null && !p.Completed && stage.Retry?.Key == "fresh-attempt")) ||
                    stage.Dependencies.Any(d => !progress.Stages.Any(x => x.StageId == d && x.Completed)))
                    return null;
            }
            if (progress.Stages.Count == 0 || progress.Stages.Max(p => p.LastEnd) != progress.LastEnd)
                return null;
        }
        return progress;
    }

    internal static bool ValidAbandonment(NativeManufacturingAbandonmentPolicy policy) =>
        policy.Preserve is not null && policy.Destroy is not null &&
        policy.Preserve.Count <= 128 && policy.Destroy.Count <= 128 &&
        policy.Preserve.Concat(policy.Destroy).All(NativeCraftingQuirks.ValidReference) &&
        policy.Preserve.Concat(policy.Destroy).Distinct().Count() == policy.Preserve.Count + policy.Destroy.Count;

    internal static IReadOnlyList<NativeCraftingRequirementCheckpoint> AbandonmentCheckpoints(NativeCraftingScope scope) =>
        Checkpoints(scope, new(NativeCraftingPlanStatus.Resolved, "manufacturing-abandonment",
            ActivityCompleted: true, Boundary: NativeCraftingCompletionKind.Activity));

    internal static NativeCraftingStep Abandon(NativeCraftingScope scope, NativeCraftingRecipeStageDefinition[] stages,
        NativeManufacturingAbandonmentPolicy policy)
    {
        NativeCraftingStep Fail(string issue, NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved) =>
            new(status, issue, [], [], []);
        if (scope.Invocation.Id != "root" || scope.Context.Activity is not { Lifecycle: "working" } activity ||
            ReadProgress(scope, stages) is not { } progress || !ValidAbandonment(policy))
            return Fail("manufacturing-abandonment-unresolved");
        var stock = scope.Intermediates.OrderBy(i => i.Product.ProductId, StringComparer.Ordinal).ToArray();
        if (stock.Length > 128 || stock.Any(i => i.InvocationId != scope.Invocation.Id ||
            i.ProcedureId != "manufacturing" || i.Definition != scope.Recipe?.Reference ||
            !stages.Any(s => s.Products?.Any(p => p.Kind == NativeCraftingProductKind.Intermediate &&
                p.Definition == i.Product.Definition) == true) ||
            !policy.Preserve.Contains(i.Product.Definition) && !policy.Destroy.Contains(i.Product.Definition)))
            return Fail("manufacturing-abandonment-stock-disposition-unresolved");
        var occurrence = Identity("abandonment", activity.ActivityId,
            activity.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var binding = new NativeCraftingInputBinding(Context: new(MechanicalContext: JsonSerializer.SerializeToElement(new {
            recipe = scope.Recipe!.Reference, activity = activity.ActivityId, revision = activity.Revision,
            stock, policy
        })));
        var input = scope.GetInput(AbandonKey, occurrence, binding);
        if (input is null)
        {
            if (scope.IsInputOccurrenceCommitted(AbandonKey, occurrence) ||
                scope.InputOccurrences(AbandonKey).Any(i => i.OccurrenceId == occurrence))
                return Fail("manufacturing-abandonment-evidence-invalid");
            return new(NativeCraftingPlanStatus.NeedsInput, "manufacturing-abandonment-confirmation-required", [], [],
                [new(AbandonKey, "abandonment-confirmation", OccurrenceId: occurrence, Binding: binding)]);
        }
        if (input.Origin != NativeCraftingInputOrigin.VerifiedChoice || !NativeCraftingQuirks.Id(input.EventId) ||
            input.Value.ValueKind != JsonValueKind.True)
            return Fail("manufacturing-abandonment-evidence-invalid");
        var outcomes = NativeCraftingRecipeRequirements.EvaluateDue(scope, AbandonmentCheckpoints(scope));
        if (outcomes.Any(o => o.Satisfied is null)) return Fail("manufacturing-abandonment-qualification-unresolved");
        if (outcomes.Any(o => o.Satisfied == false))
            return Fail("manufacturing-abandonment-qualification-unmet", NativeCraftingPlanStatus.Ineligible);
        var preserve = stock.Where(i => policy.Preserve.Contains(i.Product.Definition)).Select(i =>
            new NativeCraftingIntermediateTransfer(Identity("preserve", input.EventId!, i.Product.ProductId),
                i.InvocationId, i.Product.ProductId, i.Product.Quantity,
                Identity("preserved-product", input.EventId!, i.Product.ProductId))).ToArray();
        var destroy = stock.Where(i => policy.Destroy.Contains(i.Product.Definition)).Select(i =>
            new NativeCraftingIntermediateUse(Identity("destroy", input.EventId!, i.Product.ProductId),
                i.InvocationId, i.Product.ProductId, i.Product.Quantity)).ToArray();
        return new(NativeCraftingPlanStatus.Resolved, "manufacturing-abandoned", [], [], [],
            ActivityUpdate: new("abandoned", SchemaVersion, NativeCraftingRecipeDefinitionCodec.Encode(progress)),
            IntermediateUses: destroy, Completion: NativeCraftingCompletionKind.Activity, IntermediateTransfers: preserve);
    }

    private static WorkPlan EvaluateWork(NativeCraftingScope scope, NativeCraftingRecipeStageDefinition[] stages,
        bool partialBatches, bool planning, bool concurrentStages)
    {
        WorkPlan Fail(string reason, NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved) =>
            new(status, reason);
        if (scope.Context.ActivityId is not { } activityId) return Fail("manufacturing-activity-required");
        var previous = scope.Context.Activity;
        var progress = ReadProgress(scope, stages);
        if (progress is null) return Fail("manufacturing-progress-invalid");
        var done = progress.Stages.Where(p => p.Completed).Select(p => p.StageId).ToArray();
        var ready = NativeCraftingRecipeStages.Ready(stages.Select(s => new NativeCraftingRecipeStage(s.Id, s.Dependencies)).ToArray(), done);
        if (!ready.Resolved || ready.Ready.Count == 0) return Fail("manufacturing-stage-unavailable");
        var revision = previous?.Revision ?? -1;
        var occurrence = Identity("window", activityId, scope.Invocation.Id, revision.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var binding = new NativeCraftingInputBinding(Context: new(MechanicalContext: JsonSerializer.SerializeToElement(new {
            recipe = scope.Recipe!.Reference, activityId, invocation = scope.Invocation.Id, revision, previousEnd = progress.LastEnd,
            ready = ready.Ready.Order(StringComparer.Ordinal).ToArray()
        })));
        var input = planning ? scope.InspectInput(WindowKey, occurrence, binding) : scope.GetInput(WindowKey, occurrence, binding);
        if (input is null)
        {
            if (scope.IsInputOccurrenceCommitted(WindowKey, occurrence) ||
                scope.InputOccurrences(WindowKey).Any(i => i.OccurrenceId == occurrence))
                return Fail("manufacturing-window-evidence-invalid");
            return new(NativeCraftingPlanStatus.NeedsInput, "manufacturing-work-window-required",
                Inputs: [new(WindowKey, "work-window", OccurrenceId: occurrence, Binding: binding)]);
        }
        if (input.Origin != NativeCraftingInputOrigin.VerifiedEvent || !NativeCraftingQuirks.Id(input.EventId) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingWorkWindow>(input.Value, out var window) ||
            window is null || !ready.Ready.Contains(window.StageId, StringComparer.Ordinal) ||
            window.Start < 0 || window.End < window.Start ||
            (progress.FirstStart is long first && window.Start < first) ||
            (!concurrentStages && progress.LastEnd is long cursor && window.Start < cursor) ||
            (!concurrentStages && window.Cohort is not null))
            return Fail("manufacturing-work-window-invalid");
        var selected = stages.Single(s => s.Id == window.StageId);
        var prior = progress.Stages.SingleOrDefault(p => p.StageId == selected.Id);
        if ((prior?.LastEnd is long stageCursor && window.Start < stageCursor) ||
            selected.Dependencies.Any(d => progress.Stages.Single(p => p.StageId == d).LastEnd > window.Start))
            return Fail("manufacturing-stage-window-precedes-prerequisite");
        var previousWork = prior?.Work ?? Zero;
        var reservations = (progress.Reservations ?? []).ToList();
        NativeCraftingWorkAmount nextWork;
        bool complete;
        if (selected.Work is { } target && selected.Attendance is { } attendance)
        {
            if (window.End == window.Start) return Fail("manufacturing-empty-work-window");
            var authorized = scope.ParticipantsForRole(attendance.Role)
                .Where(p => attendance.ContributionKey is null || scope.Contributors(attendance.ContributionKey)
                    .Any(c => c.Role == attendance.Role && c.CharacterId == p.CharacterId)).ToArray();
            if (concurrentStages)
            {
                if (window.Cohort is not { Count: > 0 and <= 128 } ||
                    window.Cohort.Distinct(StringComparer.Ordinal).Count() != window.Cohort.Count ||
                    window.Cohort.Any(id => !authorized.Any(p => p.CharacterId == id)) ||
                    reservations.Any(r => window.Cohort.Contains(r.CharacterId, StringComparer.Ordinal) &&
                        r.Start < window.End && window.Start < r.End))
                    return Fail("manufacturing-concurrent-cohort-unresolved");
                authorized = authorized.Where(p => window.Cohort.Contains(p.CharacterId, StringComparer.Ordinal)).ToArray();
                // The entire verified window reserves the selected cohort.
                // Absence or passive presence does not permit a second stage
                // to credit that actor in an overlapping window.
                reservations.AddRange(authorized.Select(p =>
                    new NativeManufacturingWorkReservation(selected.Id, p.CharacterId, window.Start, window.End)));
                if (reservations.Count > 256) return Fail("manufacturing-reservation-limit");
            }
            var actors = authorized.OrderBy(p => p.CharacterId, StringComparer.Ordinal)
                .Select(p => new NativeCraftingRecipeAttendanceActor(p.CharacterId,
                    Identity("attendance", occurrence, selected.Id, p.CharacterId))).ToArray();
            // The attendance helper verifies complete actor-bound coverage.
            // No contribution is inferred merely from a role assignment.
            var stageIdentity = Identity("stage", activityId, scope.Invocation.Id, selected.Id);
            var work = planning ? NativeCraftingRecipeAttendance.Inspect(scope, attendance, target, previousWork,
                window.Start, window.End, prior?.LastEnd, AttendanceKey, stageIdentity, actors) :
                NativeCraftingRecipeAttendance.Claim(scope, attendance, target, previousWork,
                window.Start, window.End, prior?.LastEnd, AttendanceKey, stageIdentity, actors);
            if (work.Status == NativeCraftingPlanStatus.NeedsInput)
                return new(work.Status, work.Issue ?? "manufacturing-attendance-required", Stage: selected,
                    Window: window, WindowEvent: input.EventId, Inputs: work.RequiredInputs);
            if (work.Status != NativeCraftingPlanStatus.Resolved) return Fail(work.Issue ?? "manufacturing-work-unresolved");
            if (work.ContinuousCoverage == false && attendance.RequireContinuous)
                return Fail("manufacturing-continuous-attendance-unmet", NativeCraftingPlanStatus.Ineligible);
            if (work.Work?.Amount is not { } amount) return Fail("manufacturing-work-unresolved");
            nextWork = amount;
            complete = work.Work.TargetsMet;
            // A verified interruption may advance the cursor without granting
            // labor; it must not silently complete a stage.
        }
        else
        {
            if (window.End != window.Start || window.Cohort is { Count: > 0 }) return Fail("manufacturing-instant-stage-window-invalid");
            nextWork = Zero;
            complete = true;
        }
        var duration = window.End - window.Start;
        var priorDuration = prior?.OperatingDuration ?? 0;
        if (duration > long.MaxValue - priorDuration) return Fail("manufacturing-duration-overflow");
        var updated = new NativeManufacturingProgress(Math.Max(window.End, progress.LastEnd ?? window.End),
            [.. progress.Stages.Where(p => p.StageId != selected.Id),
                new(selected.Id, nextWork, window.End, complete, priorDuration + duration)],
            progress.FirstStart ?? window.Start, reservations);
        var terminal = complete && updated.Stages.Count == stages.Length && updated.Stages.All(p => p.Completed);
        var hasFinal = selected.Products?.Any(p => p.Kind == NativeCraftingProductKind.Final) == true;
        if (complete && !terminal && hasFinal && !partialBatches) return Fail("manufacturing-partial-batch-not-authorized");
        var boundary = terminal ? TerminalBoundary(scope) :
            complete && hasFinal ? NativeCraftingCompletionKind.Batch :
            complete ? NativeCraftingCompletionKind.Stage : NativeCraftingCompletionKind.Operation;
        return new(NativeCraftingPlanStatus.Resolved, "manufacturing-work-resolved", updated, selected,
            window, input.EventId, complete, terminal, boundary);
    }

    private static IReadOnlyList<NativeCraftingMaterialRequirement> DueMaterials(WorkPlan work) =>
        work.StageCompleted ? work.Stage!.Materials ?? [] : [];
    private static NativeCraftingRecipePoolRequirement[]? DuePools(WorkPlan work,
        NativeCraftingRecipePoolRequirement[] sessionPools, NativeManufacturingPeriodCost[] periodPools)
    {
        var result = (work.Stage!.Work is not null ? sessionPools : [])
            .Concat(work.StageCompleted ? work.Stage.Pools ?? [] : []).ToList();
        var end = work.Progress!.Stages.Single(p => p.StageId == work.Stage.Id).OperatingDuration;
        var start = end - (work.Window!.End - work.Window.Start);
        foreach (var schedule in periodPools.Where(p => p.StageId == work.Stage.Id))
        {
            long Count(long duration) => duration / schedule.PeriodDuration +
                (schedule.ChargeStartedPeriod && duration % schedule.PeriodDuration != 0 ? 1 : 0);
            var periods = Count(end) - Count(start);
            if (periods < 0 || periods > int.MaxValue / schedule.Cost.Amount) return null;
            if (periods > 0)
                result.Add(schedule.Cost with { Amount = checked((int)periods * schedule.Cost.Amount) });
        }
        return result.Count <= 128 ? result.ToArray() : null;
    }

    private static (string Occurrence, NativeCraftingInputBinding Binding) AllocationBinding(NativeCraftingScope scope,
        WorkPlan work, IReadOnlyList<NativeCraftingMaterialRequirement> materialRequirements,
        NativeCraftingRecipePoolRequirement[] poolRequirements)
    {
        var stage = work.Stage!;
        var occurrence = Identity("allocation", work.WindowEvent!, stage.Id);
        return (occurrence, new(Context: new(MechanicalContext: JsonSerializer.SerializeToElement(new {
            recipe = scope.Recipe!.Reference, activity = scope.Context.ActivityId, stage = stage.Id,
            windowEvent = work.WindowEvent, work.StageCompleted, materialRequirements, poolRequirements
        }))));
    }

    private static string CheckAttempt(WorkPlan work, string allocationEvent, NativeCraftingRecipeCheckDefinition check) =>
        Identity("attempt", work.WindowEvent!, work.Stage!.Id, check.Id, allocationEvent);

    private static NativeCraftingCompletionKind TerminalBoundary(NativeCraftingScope scope) =>
        scope.Invocation.Id == "root" ? NativeCraftingCompletionKind.Activity : NativeCraftingCompletionKind.Invocation;

    private static WorkPlan ApplyOutcome(NativeCraftingScope scope, WorkPlan work, NativeCraftingOutcome outcome)
    {
        if (!outcome.Catastrophic) return work;
        var retry = work.Stage!.Retry?.Key == "fresh-attempt";
        var progress = work.Progress!;
        if (retry)
            progress = progress with { Stages = [.. progress.Stages.Where(p => p.StageId != work.Stage.Id),
                new(work.Stage.Id, Zero, work.Window!.End, false)] };
        return work with { Progress = progress, Catastrophic = true, Retry = retry,
            ActivityCompleted = !retry, StageCompleted = false,
            Boundary = retry ? NativeCraftingCompletionKind.Operation : TerminalBoundary(scope) };
    }

    private static IReadOnlyList<NativeCraftingRequirementCheckpoint> Checkpoints(NativeCraftingScope scope, WorkPlan work)
    {
        var revision = scope.Context.Activity?.Revision ?? -1;
        var occurrence = Identity("requirement", scope.Context.ActivityId ?? "", scope.Invocation.Id, revision.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var result = new List<NativeCraftingRequirementCheckpoint>();
        foreach (var key in scope.Requirements.Where(r => r.Phase == NativeCraftingRequirementPhase.Execution &&
                (r.PhaseKey is null || r.PhaseKey == work.Stage?.Id)).Select(r => r.PhaseKey).Distinct())
            result.Add(new(NativeCraftingRequirementPhase.Execution, occurrence, key));
        if (work.Status != NativeCraftingPlanStatus.Resolved) return result;
        if (work.StageCompleted && scope.Requirements.Any(r => r.Phase == NativeCraftingRequirementPhase.Stage && r.PhaseKey == work.Stage!.Id))
            result.Add(new(NativeCraftingRequirementPhase.Stage, occurrence, work.Stage!.Id));
        foreach (var boundary in new[] { NativeCraftingCompletionKind.Operation, work.Boundary }.Distinct())
            if (scope.Requirements.Any(r => r.Phase == NativeCraftingRequirementPhase.Completion &&
                    (r.CompletionBoundary == boundary || r.CompletionBoundary is null &&
                        boundary is NativeCraftingCompletionKind.Batch or NativeCraftingCompletionKind.Activity or NativeCraftingCompletionKind.Invocation)))
                result.Add(new(NativeCraftingRequirementPhase.Completion, occurrence + "-" + boundary, CompletionBoundary: boundary));
        return result;
    }

    internal static IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope,
        NativeCraftingRecipeDefinitionPolicy policy, NativeCraftingRecipeStageDefinition[] stages, bool partialBatches,
        NativeCraftingRecipePoolRequirement[] sessionPools, NativeManufacturingPeriodCost[] periodPools, string? activityAbility, bool concurrentStages, NativeManufacturingCheckDestination[] destinations)
    {
        var work = EvaluateWork(scope, stages, partialBatches, true, concurrentStages);
        if (work.Status == NativeCraftingPlanStatus.Resolved && work.StageCompleted && work.Stage?.Checks is { Count: > 0 })
        {
            var materials = DueMaterials(work);
            var pools = DuePools(work, sessionPools, periodPools);
            if (pools is null) return Checkpoints(scope, work with { Status = NativeCraftingPlanStatus.Unresolved });
            var allocationEvent = work.WindowEvent!;
            if (materials.Count != 0 || pools.Length != 0)
            {
                var (occurrence, binding) = AllocationBinding(scope, work, materials, pools);
                var input = scope.InspectInput(AllocationKey, occurrence, binding);
                if (input?.Origin != NativeCraftingInputOrigin.VerifiedChoice || !NativeCraftingQuirks.Id(input.EventId))
                    return Checkpoints(scope, work with { Status = NativeCraftingPlanStatus.NeedsInput });
                allocationEvent = input.EventId!;
            }
            var result = NativeManufacturingQualityPlan.Resolve(scope, policy, work.Stage.Checks, work.Stage.Products ?? [],
                destinations.Where(d => d.StageId == work.Stage.Id).ToArray(), c => CheckAttempt(work, allocationEvent, c),
                activityAbility, planning: true, cohort: work.Window?.Cohort);
            if (result.Status != NativeCraftingPlanStatus.Resolved)
                return Checkpoints(scope, work with { Status = result.Status });
            if (result.Catastrophic) work = ApplyOutcome(scope, work, result.Entries.Last().Result.Outcome!);
        }
        return Checkpoints(scope, work);
    }

    internal static NativeCraftingStep Resolve(NativeCraftingScope scope, NativeCraftingRecipeDefinitionPolicy policy,
        NativeCraftingRecipeStageDefinition[] stages, bool partialBatches, NativeCraftingRecipePoolRequirement[] sessionPools,
        NativeManufacturingPeriodCost[] periodPools, string? activityAbility, Func<NativeCraftingScope, NativeManufacturingQuirkConfiguration?>? verifiedQuirkConfiguration,
        bool concurrentStages, NativeManufacturingOrdinaryTransferRule[] ordinaryTransfers,
        NativeManufacturingMaterialAuthority? materialAuthority, NativeManufacturingCheckDestination[] destinations,
        NativeManufacturingAbandonmentPolicy? catastropheStock)
    {
        NativeCraftingStep Fail(string issue, NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved) =>
            new(status, issue, [], [], []);
        NativeCraftingStep Pending(string issue, IReadOnlyList<NativeCraftingInput> inputs) =>
            new(NativeCraftingPlanStatus.NeedsInput, issue, [], [], inputs);

        var work = EvaluateWork(scope, stages, partialBatches, false, concurrentStages);
        if (work.Status == NativeCraftingPlanStatus.NeedsInput) return Pending(work.Issue, work.Inputs ?? []);
        if (work.Status != NativeCraftingPlanStatus.Resolved || work.Stage is not { } stage ||
            work.Progress is not { } progress || work.WindowEvent is not { } eventId)
            return Fail(work.Issue, work.Status);

        // Ongoing actor qualification precedes requests for expenditure or
        // check evidence. Completion checkpoints depend on the actual check.
        var executionRequirements = NativeCraftingRecipeRequirements.EvaluateDue(scope,
            Checkpoints(scope, work).Where(c => c.Phase == NativeCraftingRequirementPhase.Execution).ToArray());
        if (executionRequirements.Any(r => r.Satisfied is null)) return Fail("manufacturing-timed-requirement-unresolved");
        if (executionRequirements.Any(r => r.Satisfied == false))
            return Fail("manufacturing-timed-requirement-not-satisfied", NativeCraftingPlanStatus.Ineligible);

        // Material and stage-pool costs are due once at stage completion.
        // Session pools are explicitly authored per resolved work window; no
        // rate or calendar period is inferred. All costs are claimed atomically.
        var materialRequirements = DueMaterials(work);
        var poolRequirements = DuePools(work, sessionPools, periodPools);
        if (poolRequirements is null) return Fail("manufacturing-period-cost-overflow");
        var allocationEvent = eventId;
        NativeCraftingMaterialPlan materials = new(NativeCraftingPlanStatus.Resolved, [], [], []);
        NativeCraftingRecipePoolPlan pools = new(NativeCraftingPlanStatus.Resolved, []);
        if (materialRequirements.Count != 0 || poolRequirements.Length != 0)
        {
            var (occurrence, binding) = AllocationBinding(scope, work, materialRequirements, poolRequirements);
            var input = scope.GetInput(AllocationKey, occurrence, binding);
            if (input is null)
            {
                if (scope.IsInputOccurrenceCommitted(AllocationKey, occurrence) ||
                    scope.InputOccurrences(AllocationKey).Any(i => i.OccurrenceId == occurrence))
                    return Fail("manufacturing-stage-allocation-invalid");
                return Pending("manufacturing-stage-allocation-required",
                    [new(AllocationKey, "stage-allocation", OccurrenceId: occurrence, Binding: binding)]);
            }
            if (input.Origin != NativeCraftingInputOrigin.VerifiedChoice || !NativeCraftingQuirks.Id(input.EventId) ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingStageAllocations>(input.Value, out var allocations) ||
                allocations is null || allocations.Materials is null || allocations.Pools is null ||
                allocations.Materials.Count > 128 || allocations.Pools.Count > 128 ||
                allocations.Materials.Any(a => a is null || !NativeCraftingQuirks.Id(a.UseId)) ||
                allocations.Pools.Any(a => a is null || !NativeCraftingQuirks.Id(a.UseId)) ||
                allocations.Materials.Select(a => a.UseId).Concat(allocations.Pools.Select(a => a.UseId))
                    .Distinct(StringComparer.Ordinal).Count() != allocations.Materials.Count + allocations.Pools.Count)
                return Fail("manufacturing-stage-allocation-invalid");
            allocationEvent = input.EventId!;
            materials = NativeManufacturingMaterials.Plan(scope, materialRequirements,
                allocations.Materials.Select(a => a with { UseId = Identity("material", input.EventId!, a.UseId) }).ToArray(), materialAuthority);
            if (materials.Status != NativeCraftingPlanStatus.Resolved) return Fail(materials.Issue ?? "manufacturing-materials-unresolved", materials.Status);
            pools = NativeCraftingRecipePools.Plan(scope, poolRequirements,
                allocations.Pools.Select(a => a with { UseId = Identity("pool", input.EventId!, a.UseId) }).ToArray());
            if (pools.Status != NativeCraftingPlanStatus.Resolved) return Fail(pools.Issue ?? "manufacturing-pools-unresolved", pools.Status);
        }
        NativeManufacturingQualityPlan.Resolution? qualityPlan = null;
        if (work.StageCompleted && stage.Checks is { Count: > 0 })
        {
            qualityPlan = NativeManufacturingQualityPlan.Resolve(scope, policy, stage.Checks, stage.Products ?? [],
                destinations.Where(d => d.StageId == stage.Id).ToArray(), c => CheckAttempt(work, allocationEvent, c),
                activityAbility, cohort: work.Window?.Cohort);
            if (qualityPlan.Status == NativeCraftingPlanStatus.NeedsInput)
                return Pending(qualityPlan.Reason, qualityPlan.Inputs ?? []);
            if (qualityPlan.Status != NativeCraftingPlanStatus.Resolved) return Fail(qualityPlan.Reason, qualityPlan.Status);
            if (qualityPlan.Catastrophic) work = ApplyOutcome(scope, work, qualityPlan.Entries.Last().Result.Outcome!);
            progress = work.Progress!;
        }
        var requirements = NativeCraftingRecipeRequirements.EvaluateDue(scope,
            Checkpoints(scope, work).Where(c => c.Phase != NativeCraftingRequirementPhase.Execution).ToArray());
        if (requirements.Any(r => r.Satisfied is null)) return Fail("manufacturing-timed-requirement-unresolved");
        if (requirements.Any(r => r.Satisfied == false))
            return Fail("manufacturing-timed-requirement-not-satisfied", NativeCraftingPlanStatus.Ineligible);

        var products = new List<NativeCraftingProduct>();
        if (work.StageCompleted)
            foreach (var authored in stage.Products ?? [])
            {
                var product = NativeManufacturingProductDerivations.Build(scope, policy, authored,
                    Identity("product", eventId, stage.Id, authored.Id), allocationEvent, materials,
                    qualityPlan?.SingleOutcome(authored.Id)?.Result.Outcome,
                    qualityPlan?.SingleOutcome(authored.Id)?.Attempt);
                if (product is null) return Fail("manufacturing-stage-product-unresolved");
                products.Add(product);
            }
        var configuration = qualityPlan is not null || stage.QuirkPropagation is { Count: > 0 }
            ? verifiedQuirkConfiguration?.Invoke(scope) : null;
        IReadOnlyList<NativeCraftingProduct>? projectedProducts = null;
        if (work.StageCompleted && !work.Catastrophic)
        {
            var projected = NativeManufacturingMaterials.Apply(scope, materials,
                (stage.Products ?? []).Select((p, i) => (p.Id, Product: products[i])).ToDictionary(p => p.Id, p => p.Product),
                ordinaryTransfers.Where(r => r.StageId == stage.Id).ToArray(), stage.QuirkPropagation ?? [],
                materialAuthority, configuration);
            if (projected is null) return Fail("manufacturing-property-disposition-unresolved");
            projectedProducts = projected;
            products = projected.ToList();
        }
        if (!work.Catastrophic && qualityPlan is not null)
        {
            if (NativeManufacturingQualityPlan.Apply(scope, qualityPlan, stage.Products ?? [], products, configuration) is { } quality)
                return quality;
            if (projectedProducts is null || !NativeManufacturingMaterials.ValidateAfterQuality(scope, projectedProducts, products,
                    ordinaryTransfers.Where(r => r.StageId == stage.Id).ToArray(), materialAuthority, configuration))
                return Fail("manufacturing-final-quality-ineligible");
        }
        if (!work.Catastrophic && !NativeManufacturingQualityPlan.CompleteProvenance(scope, products))
            return Fail("manufacturing-production-provenance-unresolved");
        var intermediateUses = materials.IntermediateUses.ToList();
        var transfers = new List<NativeCraftingIntermediateTransfer>();
        if (work.Catastrophic && work.ActivityCompleted && scope.Invocation.Id == "root")
        {
            // The applicable stage allocations are already due. Only the
            // remaining, exact stock needs an additional explicit disposition.
            foreach (var stock in scope.Intermediates.OrderBy(s => s.Product.ProductId, StringComparer.Ordinal))
            {
                var consumed = materials.IntermediateUses.Where(u => u.InvocationId == stock.InvocationId &&
                    u.ProductId == stock.Product.ProductId).Sum(u => u.Quantity);
                if (consumed > stock.Product.Quantity) return Fail("manufacturing-catastrophe-stock-invalid");
                var remaining = stock.Product.Quantity - consumed;
                if (remaining == 0) continue;
                if (catastropheStock is null || stock.InvocationId != scope.Invocation.Id ||
                    stock.ProcedureId != "manufacturing" || stock.Definition != scope.Recipe?.Reference ||
                    !stages.Any(s => s.Products?.Any(p => p.Kind == NativeCraftingProductKind.Intermediate &&
                        p.Definition == stock.Product.Definition) == true))
                    return Fail("manufacturing-catastrophe-stock-disposition-unresolved");
                if (catastropheStock.Preserve.Contains(stock.Product.Definition))
                {
                    if (consumed != 0 && (stock.Product.Properties.Count != 0 || stock.Product.Quirks.Count != 0))
                        return Fail("manufacturing-catastrophe-property-split-unresolved");
                    transfers.Add(new(Identity("catastrophe-preserve", eventId, stock.Product.ProductId),
                        stock.InvocationId, stock.Product.ProductId, remaining,
                        Identity("catastrophe-preserved-product", eventId, stock.Product.ProductId)));
                }
                else if (catastropheStock.Destroy.Contains(stock.Product.Definition))
                    intermediateUses.Add(new(Identity("catastrophe-destroy", eventId, stock.Product.ProductId),
                        stock.InvocationId, stock.Product.ProductId, remaining));
                else return Fail("manufacturing-catastrophe-stock-disposition-unresolved");
            }
        }
        var lifecycle = work.ActivityCompleted ? (work.Catastrophic ? "failed" : "completed") : "working";
        var child = scope.Invocation.Id != "root";
        var encodedProgress = NativeCraftingRecipeDefinitionCodec.Encode(progress);
        JsonElement? composedProgress = child ? NativeCraftingRecipeDefinitionCodec.Encode(
            new NativeManufacturingComposedState(scope.Context.ActivityId!, scope.Invocation.Id, scope.Recipe!.Reference,
                scope.Context.Fingerprint, checked((scope.Context.Activity?.Revision ?? -1) + 1),
                SchemaVersion, lifecycle, progress)) : null;
        return new(NativeCraftingPlanStatus.Resolved,
            work.Catastrophic ? (work.Retry ? "manufacturing-stage-restart-required" : "manufacturing-catastrophic-failure") :
            work.ActivityCompleted ? "manufacturing-completed" : work.StageCompleted ? "manufacturing-stage-completed" : "manufacturing-working",
            materials.Resources, products, [],
            ActivityUpdate: child ? null : new(lifecycle, SchemaVersion, encodedProgress),
            ComposedProgress: composedProgress,
            PoolSpends: pools.Spends, IntermediateUses: intermediateUses, Completion: work.Boundary,
            IntermediateTransfers: transfers);
    }

    private static string Identity(string kind, params string[] parts) =>
        "manufacturing-" + kind + "-" + Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(parts)));
}
