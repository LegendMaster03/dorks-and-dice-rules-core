using System.Security.Cryptography;
using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Authority-verified game-time window for one selected ready stage.
/// Units are the exact authored recipe's game-time units, not wall-clock time.</summary>
public sealed record NativeManufacturingWorkWindow(string StageId, long Start, long End);
public sealed record NativeManufacturingStageAllocations(
    IReadOnlyList<NativeCraftingMaterialAllocation> Materials,
    IReadOnlyList<NativeCraftingRecipePoolAllocation> Pools);
public sealed record NativeManufacturingStageProgress(string StageId, NativeCraftingWorkAmount Work,
    long? LastEnd, bool Completed);
public sealed record NativeManufacturingProgress(long? LastEnd, IReadOnlyList<NativeManufacturingStageProgress> Stages);

/// <summary>Root-owned staged Manufacturing. Foundation supplies revisions,
/// exclusive input events, requirement receipts, intermediate stock and the
/// atomic plan. No parallel time engine or inventory is introduced.</summary>
internal static class NativeManufacturingActivity
{
    internal const string WindowKey = "manufacturing-work-window";
    internal const string AttendanceKey = "manufacturing-attendance";
    internal const string AllocationKey = "manufacturing-stage-allocations";
    private const int SchemaVersion = 1;
    private static readonly NativeCraftingWorkAmount Zero = new(0, 0);
    internal static IReadOnlyDictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>> RequirementPhases { get; } =
        new[] { "competency", "skill-proficiency", "tool", "equipment", "facility", "verified-fact" }
            .ToDictionary(k => k, _ => (IReadOnlySet<NativeCraftingRequirementPhase>)new HashSet<NativeCraftingRequirementPhase> {
                NativeCraftingRequirementPhase.Execution, NativeCraftingRequirementPhase.Stage, NativeCraftingRequirementPhase.Completion
            }, StringComparer.Ordinal);

    internal static bool ValidStages(NativeCraftingScope scope, NativeCraftingRecipeStageDefinition[] stages,
        bool partialBatches, NativeCraftingRecipePoolRequirement[] sessionPools)
    {
        // Persistent children need parent-owned composed progress, not access
        // to the root's activity snapshot. That contract is not implemented yet.
        if (scope.Invocation.Id != "root" || stages.Length == 0 ||
            stages.Any(s => s.Checks is { Count: > 0 } || s.Failure is not null || s.Retry is not null ||
                s.QuirkPropagation is { Count: > 0 } ||
                (s.Work is null && s.Attendance is not null) ||
                (s.Work is { } w && (w.ActiveLabor == 0 && w.Elapsed == 0 || s.Attendance is null)) ||
                s.Materials?.Any(m => m.RetainedQuantity != 0) == true ||
                s.Products?.Any(p => p.Kind == NativeCraftingProductKind.Recovery ||
                    p.RecoverySourceId is not null || p.Properties is { Count: > 0 }) == true ||
                (s.Pools ?? []).Any(p => sessionPools.Any(sp => sp.Id == p.Id))))
            return false;
        var ids = stages.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        if (scope.Requirements.Any(r =>
            (r.Phase is NativeCraftingRequirementPhase.Stage or NativeCraftingRequirementPhase.Execution &&
                r.PhaseKey is not null && !ids.Contains(r.PhaseKey)) ||
            (r.Phase == NativeCraftingRequirementPhase.Completion &&
                (r.PhaseKey is not null || r.CompletionBoundary == NativeCraftingCompletionKind.Invocation ||
                    (r.CompletionBoundary == NativeCraftingCompletionKind.Batch && !partialBatches)))))
            return false;
        return true;
    }

    private sealed record WorkPlan(NativeCraftingPlanStatus Status, string Issue,
        NativeManufacturingProgress? Progress = null, NativeCraftingRecipeStageDefinition? Stage = null,
        NativeManufacturingWorkWindow? Window = null, string? WindowEvent = null,
        bool StageCompleted = false, bool ActivityCompleted = false,
        NativeCraftingCompletionKind Boundary = NativeCraftingCompletionKind.Operation,
        IReadOnlyList<NativeCraftingInput>? Inputs = null);

    private static WorkPlan EvaluateWork(NativeCraftingScope scope, NativeCraftingRecipeStageDefinition[] stages,
        bool partialBatches, bool planning)
    {
        WorkPlan Fail(string reason, NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved) =>
            new(status, reason);
        if (scope.Context.ActivityId is not { } activityId) return Fail("manufacturing-activity-required");
        var previous = scope.Context.Activity;
        NativeManufacturingProgress progress = new(null, []);
        if (previous is not null)
        {
            if (previous.Lifecycle != "working" || previous.SchemaVersion != SchemaVersion ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingProgress>(previous.Progress, out var saved) ||
                saved is null || saved.Stages is null || saved.LastEnd is null or < 0 ||
                saved.Stages.Count > stages.Length ||
                saved.Stages.Any(p => p is null || p.Work is null || p.LastEnd is null or < 0 ||
                    p.LastEnd > saved.LastEnd || !stages.Any(s => s.Id == p.StageId)) ||
                saved.Stages.Select(p => p.StageId).Distinct(StringComparer.Ordinal).Count() != saved.Stages.Count)
                return Fail("manufacturing-progress-invalid");
            progress = saved;
            foreach (var p in progress.Stages)
            {
                var stage = stages.Single(s => s.Id == p.StageId);
                var savedTarget = stage.Work ?? new NativeCraftingWorkTarget(0, 0);
                if (p.Work.ActiveLabor < 0 || p.Work.Elapsed < 0 ||
                    p.Work.ActiveLabor > savedTarget.ActiveLabor || p.Work.Elapsed > savedTarget.Elapsed ||
                    p.Completed != (p.Work.ActiveLabor == savedTarget.ActiveLabor && p.Work.Elapsed == savedTarget.Elapsed) ||
                    stage.Dependencies.Any(d => !progress.Stages.Any(x => x.StageId == d && x.Completed)))
                    return Fail("manufacturing-progress-invalid");
            }
            if (progress.Stages.Count == 0 || progress.Stages.Max(p => p.LastEnd) != progress.LastEnd)
                return Fail("manufacturing-progress-cursor-invalid");
        }
        var done = progress.Stages.Where(p => p.Completed).Select(p => p.StageId).ToArray();
        var ready = NativeCraftingRecipeStages.Ready(stages.Select(s => new NativeCraftingRecipeStage(s.Id, s.Dependencies)).ToArray(), done);
        if (!ready.Resolved || ready.Ready.Count == 0) return Fail("manufacturing-stage-unavailable");
        var revision = previous?.Revision ?? -1;
        var occurrence = Identity("window", activityId, revision.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var binding = new NativeCraftingInputBinding(Context: new(MechanicalContext: JsonSerializer.SerializeToElement(new {
            recipe = scope.Recipe!.Reference, activityId, revision, previousEnd = progress.LastEnd,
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
            (progress.LastEnd is long cursor && window.Start < cursor))
            return Fail("manufacturing-work-window-invalid");
        var selected = stages.Single(s => s.Id == window.StageId);
        var prior = progress.Stages.SingleOrDefault(p => p.StageId == selected.Id);
        var previousWork = prior?.Work ?? Zero;
        NativeCraftingWorkAmount nextWork;
        bool complete;
        if (selected.Work is { } target && selected.Attendance is { } attendance)
        {
            if (window.End == window.Start) return Fail("manufacturing-empty-work-window");
            var actors = scope.ParticipantsForRole(attendance.Role)
                .Where(p => attendance.ContributionKey is null || scope.Contributors(attendance.ContributionKey)
                    .Any(c => c.Role == attendance.Role && c.CharacterId == p.CharacterId))
                .OrderBy(p => p.CharacterId, StringComparer.Ordinal)
                .Select(p => new NativeCraftingRecipeAttendanceActor(p.CharacterId,
                    Identity("attendance", occurrence, selected.Id, p.CharacterId))).ToArray();
            // The attendance helper verifies complete actor-bound coverage.
            // No contribution is inferred merely from a role assignment.
            var stageIdentity = Identity("stage", activityId, selected.Id);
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
            if (window.End != window.Start) return Fail("manufacturing-instant-stage-window-invalid");
            nextWork = Zero;
            complete = true;
        }
        var updated = new NativeManufacturingProgress(window.End,
            [.. progress.Stages.Where(p => p.StageId != selected.Id),
                new(selected.Id, nextWork, window.End, complete)]);
        var terminal = complete && updated.Stages.Count == stages.Length && updated.Stages.All(p => p.Completed);
        var hasFinal = selected.Products?.Any(p => p.Kind == NativeCraftingProductKind.Final) == true;
        if (complete && !terminal && hasFinal && !partialBatches) return Fail("manufacturing-partial-batch-not-authorized");
        var boundary = terminal ? NativeCraftingCompletionKind.Activity :
            complete && hasFinal ? NativeCraftingCompletionKind.Batch :
            complete ? NativeCraftingCompletionKind.Stage : NativeCraftingCompletionKind.Operation;
        return new(NativeCraftingPlanStatus.Resolved, "manufacturing-work-resolved", updated, selected,
            window, input.EventId, complete, terminal, boundary);
    }

    private static IReadOnlyList<NativeCraftingRequirementCheckpoint> Checkpoints(NativeCraftingScope scope, WorkPlan work)
    {
        var revision = scope.Context.Activity?.Revision ?? -1;
        var occurrence = Identity("requirement", scope.Context.ActivityId ?? "", revision.ToString(System.Globalization.CultureInfo.InvariantCulture));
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
                        boundary is NativeCraftingCompletionKind.Batch or NativeCraftingCompletionKind.Activity)))
                result.Add(new(NativeCraftingRequirementPhase.Completion, occurrence + "-" + boundary, CompletionBoundary: boundary));
        return result;
    }

    internal static IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope,
        NativeCraftingRecipeStageDefinition[] stages, bool partialBatches) =>
        Checkpoints(scope, EvaluateWork(scope, stages, partialBatches, true));

    internal static NativeCraftingStep Resolve(NativeCraftingScope scope, NativeCraftingRecipeDefinitionPolicy policy,
        NativeCraftingRecipeStageDefinition[] stages, bool partialBatches, NativeCraftingRecipePoolRequirement[] sessionPools)
    {
        NativeCraftingStep Fail(string issue, NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved) =>
            new(status, issue, [], [], []);
        NativeCraftingStep Pending(string issue, IReadOnlyList<NativeCraftingInput> inputs) =>
            new(NativeCraftingPlanStatus.NeedsInput, issue, [], [], inputs);

        var work = EvaluateWork(scope, stages, partialBatches, false);
        if (work.Status == NativeCraftingPlanStatus.NeedsInput) return Pending(work.Issue, work.Inputs ?? []);
        if (work.Status != NativeCraftingPlanStatus.Resolved || work.Stage is not { } stage ||
            work.Progress is not { } progress || work.WindowEvent is not { } eventId)
            return Fail(work.Issue, work.Status);
        var requirements = NativeCraftingRecipeRequirements.EvaluateDue(scope, Checkpoints(scope, work));
        if (requirements.Any(r => r.Satisfied is null)) return Fail("manufacturing-timed-requirement-unresolved");
        if (requirements.Any(r => r.Satisfied == false))
            return Fail("manufacturing-timed-requirement-not-satisfied", NativeCraftingPlanStatus.Ineligible);

        // Material and stage-pool costs are due once at stage completion.
        // Session pools are explicitly authored per resolved work window; no
        // rate or calendar period is inferred. All costs are claimed atomically.
        var materialRequirements = work.StageCompleted ? stage.Materials ?? [] : [];
        var poolRequirements = (stage.Work is not null ? sessionPools : [])
            .Concat(work.StageCompleted ? stage.Pools ?? [] : []).ToArray();
        NativeCraftingMaterialPlan materials = new(NativeCraftingPlanStatus.Resolved, [], [], []);
        NativeCraftingRecipePoolPlan pools = new(NativeCraftingPlanStatus.Resolved, []);
        if (materialRequirements.Count != 0 || poolRequirements.Length != 0)
        {
            var occurrence = Identity("allocation", eventId, stage.Id);
            var binding = new NativeCraftingInputBinding(Context: new(MechanicalContext: JsonSerializer.SerializeToElement(new {
                recipe = scope.Recipe!.Reference, activity = scope.Context.ActivityId, stage = stage.Id,
                windowEvent = eventId, work.StageCompleted, materialRequirements, poolRequirements
            })));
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
            materials = NativeCraftingRecipeMaterials.Plan(scope, materialRequirements,
                allocations.Materials.Select(a => a with { UseId = Identity("material", input.EventId!, a.UseId) }).ToArray());
            if (materials.Status != NativeCraftingPlanStatus.Resolved) return Fail(materials.Issue ?? "manufacturing-materials-unresolved", materials.Status);
            if (materials.Materials.Any(m => !m.Reusable && m.Product is { } product &&
                    (product.Properties.Count != 0 || product.Quirks.Count != 0)))
                return Fail("manufacturing-property-disposition-unresolved");
            pools = NativeCraftingRecipePools.Plan(scope, poolRequirements,
                allocations.Pools.Select(a => a with { UseId = Identity("pool", input.EventId!, a.UseId) }).ToArray());
            if (pools.Status != NativeCraftingPlanStatus.Resolved) return Fail(pools.Issue ?? "manufacturing-pools-unresolved", pools.Status);
        }
        var products = new List<NativeCraftingProduct>();
        if (work.StageCompleted)
            foreach (var authored in stage.Products ?? [])
            {
                var product = policy.BuildProduct(authored, Identity("product", eventId, stage.Id, authored.Id), (_, _) => null);
                if (product is null) return Fail("manufacturing-stage-product-unresolved");
                products.Add(product);
            }
        return new(NativeCraftingPlanStatus.Resolved,
            work.ActivityCompleted ? "manufacturing-completed" : work.StageCompleted ? "manufacturing-stage-completed" : "manufacturing-working",
            materials.Resources, products, [],
            ActivityUpdate: new(work.ActivityCompleted ? "completed" : "working", SchemaVersion,
                NativeCraftingRecipeDefinitionCodec.Encode(progress)),
            PoolSpends: pools.Spends, IntermediateUses: materials.IntermediateUses, Completion: work.Boundary);
    }

    private static string Identity(string kind, params string[] parts) =>
        "manufacturing-" + kind + "-" + Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(parts)));
}
