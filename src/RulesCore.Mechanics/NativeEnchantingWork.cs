using System.Security.Cryptography;
using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>One authored stage. Pool requirements and optional check are
/// incurred once for each independently verified work interval. The check is
/// a pass gate, not an additional graduated outcome. Final production has its
/// own separately authored check or explicit checkless resolution.</summary>
public sealed record NativeEnchantingStage(string Id, IReadOnlyList<string> Dependencies,
    NativeCraftingWorkTarget Work, IReadOnlyList<NativeCraftingRecipePoolRequirement> PeriodPools,
    NativeEnchantingCheckProfile? Check = null, bool RequireContinuousAttendance = false,
    IReadOnlyList<NativeCraftingMaterialRequirement>? PeriodMaterials = null,
    IReadOnlyList<NativeCraftingMaterialRequirement>? CompletionMaterials = null,
    NativeEnchantingWorkerParticipation? Workers = null,
    NativeEnchantingFailedCheckDisposition FailedCheckDisposition = NativeEnchantingFailedCheckDisposition.RejectWithoutConsequences);

/// <summary>Explicit optional failure behavior; no inferred spend or retry.</summary>
public enum NativeEnchantingFailedCheckDisposition
{
    RejectWithoutConsequences,
    ConsumePeriodCostsAndRestartStage
}

// Opt-in auxiliary workers. Each selected worker requires independently
// verified stage qualification and attendance, not universal spellcasting.
public sealed record NativeEnchantingWorkerParticipation(int MinimumConcurrentParticipants = 1);

/// <summary>Authorized operation selection, not evidence of time or casting.
/// A null stage selects terminal publication after all stages are complete.</summary>
public sealed record NativeEnchantingWorkOperation(string PeriodId, string? StageId,
    long Start, long End, IReadOnlyList<NativeCraftingRecipePoolAllocation> Pools,
    IReadOnlyList<NativeCraftingMaterialAllocation>? Materials = null, bool Abandon = false);

public sealed record NativeEnchantingProgress(string PerformerBinding,
    IReadOnlyList<string> Completed, IReadOnlyDictionary<string, NativeCraftingWorkAmount> Work,
    IReadOnlyList<string> Periods, long? Cursor);

/// <summary>Parent-owned child progress. Persist the exact returned object in
/// the verified root activity's progress, under EnchantingChildrenKey keyed
/// by the stable child invocation ID. This is not a separate activity ledger.</summary>
public sealed record NativeEnchantingChildState(int SchemaVersion,
    NativeCraftingReference Recipe, string InvocationId, bool Closed, NativeEnchantingProgress Progress);

public sealed partial class NativeEnchantingProcedure
{
    public const string EnchantingChildrenKey = "enchantingChildren";
    private const string Window = "enchanting-window";
    private const string Attendance = "enchanting-attendance";
    private const string WorkerRole = "worker";
    private const string WorkerQualification = "enchanting-worker-qualification";
    private const string Abandonment = "enchanting-abandonment";

    private bool ValidStages(IReadOnlyList<NativeEnchantingStage>? stages)
    {
        if (stages is null || stages.Count == 0) return true;
        if (stages.Count > 32 || stages.Any(s => s is null || !Id(s.Id) || s.Id.Length > 64 ||
            s.Dependencies is null || s.Work is null || s.Work.ActiveLabor < 0 || s.Work.Elapsed < 0 ||
            (s.Work.ActiveLabor == 0 && s.Work.Elapsed == 0) ||
            (s.Work.AllowsCombinedLabor && s.Workers is null) ||
            (s.Workers is { } workers && workers.MinimumConcurrentParticipants is < 1 or > 128) ||
            s.PeriodPools is null || !ProductPolicy().ValidatePools(s.PeriodPools) ||
            !NativeCraftingRecipeMaterials.ValidateRequirements([.. (s.PeriodMaterials ?? []), .. (s.CompletionMaterials ?? [])]) ||
            (s.PeriodMaterials ?? []).Concat(s.CompletionMaterials ?? []).Any(m => m.RetainedQuantity != 0) ||
            !Enum.IsDefined(s.FailedCheckDisposition) ||
            (s.FailedCheckDisposition != NativeEnchantingFailedCheckDisposition.RejectWithoutConsequences && s.Check is null) ||
            (s.Check is { } c && !ValidCheck(c))))
            return false;
        return NativeCraftingRecipeStages.Ready(stages.Select(s =>
            new NativeCraftingRecipeStage(s.Id, s.Dependencies)).ToArray(), []).Resolved;
    }

    private static bool ValidWorkOperation(NativeEnchantingWorkOperation op) =>
        Id(op.PeriodId) && op.PeriodId.Length <= 64 && op.Pools is { Count: <= 128 } &&
        (op.Materials is null or { Count: <= 128 }) && (!op.Abandon || op.StageId is null) &&
        (op.StageId is null ? op.Start == 0 && op.End == 0 && op.Pools.Count == 0 && (op.Materials?.Count ?? 0) == 0 :
            Id(op.StageId) && op.Start >= 0 && op.End > op.Start);

    private static bool SupportedCheckpoints(NativeCraftingScope scope, NativeEnchantingRecipeProfile profile)
    {
        var stages = profile.Stages ?? [];
        return scope.Requirements.All(r => r.Phase switch {
            NativeCraftingRequirementPhase.Initiation => true,
            NativeCraftingRequirementPhase.Execution => r.PhaseKey is null or "period" ||
                stages.Any(s => s.Id == r.PhaseKey),
            NativeCraftingRequirementPhase.Stage => stages.Any(s => s.Id == r.PhaseKey),
            NativeCraftingRequirementPhase.Completion =>
                r.PhaseKey is null && (r.CompletionBoundary is null or NativeCraftingCompletionKind.Operation ||
                    (stages.Count == 0 ? r.CompletionBoundary == NativeCraftingCompletionKind.Invocation :
                        r.CompletionBoundary == NativeCraftingCompletionKind.Stage || r.CompletionBoundary == TerminalBoundary(scope))),
            _ => false
        });
    }

    private static NativeCraftingStep Stop(string reason,
        NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved) =>
        new(status, reason, [], [], []);

    private static NativeEnchantingProgress? ReadProgress(NativeCraftingScope scope,
        NativeEnchantingRecipeProfile profile, NativeEnchantingSelection selection)
    {
        if (scope.ParticipantsForRole(Role) is not { Count: 1 } actors) return null;
        // Pin performer, casting context, substitution and target for the
        // lifetime of the activity. Allocations can be selected at their due
        // checkpoints, but the authority cannot silently change the activity.
        var identityState = new {
            actor = actors[0].CharacterId, selection.Ability, selection.CastingContextId,
            selection.Target, scope.Invocation.Substitutions, recipe = scope.Recipe!.Reference,
            scope.Invocation.Id, activity = scope.Context.ActivityId
        };
        // Preserve legacy existing-item/creation identity. The provisional
        // target is exact and stable for a staged Forging child.
        var identity = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            selection.ProvisionalTarget is null ? (object)identityState :
                selection.ProvisionalTarget.PlannedProducerRecipe is null
                    ? new { identityState, selection.ProvisionalTarget }
                    : new { identityState, selection.ProvisionalTarget.ProducerInvocationId,
                        selection.ProvisionalTarget.PlannedProducerRecipe,
                        targetDefinition = profile.Transformation!.TargetDefinition })));
        NativeEnchantingProgress Initial() => new(identity, [],
            new Dictionary<string, NativeCraftingWorkAmount>(), [], null);
        var saved = scope.Context.Activity;
        NativeEnchantingProgress? progress;
        if (scope.Invocation.Id == "root")
        {
            if (saved is null) return Initial();
            if (saved.SchemaVersion != 1 || saved.Lifecycle != "working" ||
                !NativeCraftingRecipeDefinitionCodec.TryRead(saved.Progress, out progress)) return null;
        }
        else
        {
            // Only verified saved root progress is accepted, never a recipe
            // parameter or arbitrary new invocation configuration. Missing
            // state for a previously started child must not reset its work.
            if (saved is null) return scope.CommittedRequirements.Count == 0 ? Initial() : null;
            if (!saved.Progress.TryGetProperty(EnchantingChildrenKey, out var children))
                return scope.CommittedRequirements.Count == 0 ? Initial() : null;
            if (children.ValueKind != JsonValueKind.Object ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<Dictionary<string, NativeEnchantingChildState>>(children, out var states) ||
                states is null || states.Count > 32) return null;
            if (!states.TryGetValue(scope.Invocation.Id, out var state))
                return scope.CommittedRequirements.Count == 0 ? Initial() : null;
            if (scope.CommittedRequirements.Count == 0 || state is null || state.SchemaVersion != 1 ||
                state.Closed || state.Recipe != scope.Recipe!.Reference || state.InvocationId != scope.Invocation.Id)
                return null;
            progress = state.Progress;
        }
        if (progress is null || progress.PerformerBinding != identity ||
            progress.Completed is null || progress.Work is null || progress.Periods is null ||
            progress.Periods.Count > 256 || progress.Periods.Any(p => !Id(p)) ||
            progress.Periods.Distinct().Count() != progress.Periods.Count ||
            progress.Cursor is null or < 0 ||
            !NativeCraftingRecipeStages.Ready(profile.Stages!.Select(s =>
                new NativeCraftingRecipeStage(s.Id, s.Dependencies)).ToArray(), progress.Completed).Resolved)
            return null;
        foreach (var (id, amount) in progress.Work)
        {
            var stage = profile.Stages!.SingleOrDefault(s => s.Id == id);
            if (stage is null || amount is null || amount.ActiveLabor < 0 || amount.Elapsed < 0 ||
                amount.ActiveLabor > stage.Work.ActiveLabor || amount.Elapsed > stage.Work.Elapsed ||
                progress.Completed.Contains(id) !=
                    (amount.ActiveLabor == stage.Work.ActiveLabor && amount.Elapsed == stage.Work.Elapsed) ||
                stage.Dependencies.Any(d => !progress.Completed.Contains(d))) return null;
        }
        return progress.Completed.All(progress.Work.ContainsKey) ? progress : null;
    }

    private static NativeCraftingCompletionKind TerminalBoundary(NativeCraftingScope scope) =>
        scope.Invocation.Id == "root" ? NativeCraftingCompletionKind.Activity : NativeCraftingCompletionKind.Invocation;

    private static NativeCraftingStep AttachProgress(NativeCraftingScope scope, NativeCraftingStep step,
        NativeEnchantingProgress progress, bool closed, NativeCraftingCompletionKind boundary) =>
        scope.Invocation.Id == "root" ? step with {
            ActivityUpdate = new(closed ? "closed" : "working", 1, NativeCraftingRecipeDefinitionCodec.Encode(progress)),
            Completion = boundary
        } : step with {
            ComposedProgress = NativeCraftingRecipeDefinitionCodec.Encode(new NativeEnchantingChildState(
                1, scope.Recipe!.Reference, scope.Invocation.Id, closed, progress)),
            Completion = boundary
        };

    private static bool ValidNext(NativeCraftingScope scope, NativeEnchantingRecipeProfile profile,
        NativeEnchantingWorkOperation op, NativeEnchantingProgress progress)
    {
        if (progress.Periods.Count >= 256 || progress.Periods.Contains(op.PeriodId)) return false;
        // Abandonment is a separate authorized terminal command. It cannot
        // dispose of a child or unrelated provisional stock implicitly.
        if (op.Abandon) return scope.Invocation.Id == "root" && profile.AllowAbandonment &&
            scope.Context.Activity is { Lifecycle: "working" } &&
            scope.Intermediates.Count == 0 && scope.StagedItemChanges.Count == 0;
        var ready = NativeCraftingRecipeStages.Ready(profile.Stages!.Select(s =>
            new NativeCraftingRecipeStage(s.Id, s.Dependencies)).ToArray(), progress.Completed);
        if (!ready.Resolved) return false;
        // A continuous stage cannot be interrupted by crediting another
        // stage's work. Noncontinuous stages may interleave without overlap.
        if (profile.Stages!.Any(s => s.RequireContinuousAttendance && s.Id != op.StageId &&
            progress.Work.ContainsKey(s.Id) && !progress.Completed.Contains(s.Id))) return false;
        return op.StageId is null ? progress.Completed.Count == profile.Stages!.Count :
            ready.Ready.Contains(op.StageId) && (progress.Cursor is null || op.Start >= progress.Cursor);
    }

    private static IReadOnlyList<NativeCraftingRequirementCheckpoint> Checkpoints(NativeCraftingScope scope,
        string period, string? stage, bool stageComplete, NativeCraftingCompletionKind boundary)
    {
        var result = new List<NativeCraftingRequirementCheckpoint>();
        foreach (var r in scope.Requirements.Where(r => r.Phase != NativeCraftingRequirementPhase.Initiation))
        {
            NativeCraftingRequirementCheckpoint? checkpoint = r.Phase switch {
                NativeCraftingRequirementPhase.Execution when r.PhaseKey is null or "period" ||
                    (stage is not null && r.PhaseKey == stage) =>
                    new(r.Phase, period, r.PhaseKey),
                NativeCraftingRequirementPhase.Stage when stageComplete && r.PhaseKey == stage =>
                    new(r.Phase, "stage-" + stage, stage),
                NativeCraftingRequirementPhase.Completion when r.CompletionBoundary == NativeCraftingCompletionKind.Operation =>
                    new(r.Phase, period, r.PhaseKey, NativeCraftingCompletionKind.Operation),
                NativeCraftingRequirementPhase.Completion when r.CompletionBoundary == boundary ||
                    (r.CompletionBoundary is null && boundary is NativeCraftingCompletionKind.Invocation or NativeCraftingCompletionKind.Activity) =>
                    new(r.Phase, period, r.PhaseKey, boundary),
                _ => null
            };
            if (checkpoint is not null && !result.Contains(checkpoint)) result.Add(checkpoint);
        }
        return result;
    }

    private static NativeCraftingStep? EvaluateDue(NativeCraftingScope scope,
        IReadOnlyList<NativeCraftingRequirementCheckpoint> checkpoints)
    {
        var outcomes = NativeCraftingRecipeRequirements.EvaluateDue(scope, checkpoints);
        if (outcomes.Any(o => o.Satisfied == false)) return Stop("enchanting-checkpoint-ineligible", NativeCraftingPlanStatus.Ineligible);
        if (outcomes.Any(o => o.Satisfied is null)) return Stop("enchanting-checkpoint-unresolved");
        return null;
    }

    private static NativeCraftingRecipeAttendanceResult Work(NativeCraftingScope scope,
        NativeEnchantingStage stage, NativeEnchantingWorkOperation op, NativeEnchantingProgress progress, bool planning)
    {
        var previous = progress.Work.GetValueOrDefault(stage.Id) ?? new NativeCraftingWorkAmount(0, 0);
        var role = stage.Workers is null ? Role : WorkerRole;
        var policy = new NativeCraftingRecipeAttendancePolicy(role,
            stage.Workers?.MinimumConcurrentParticipants ?? 1, stage.RequireContinuousAttendance);
        var actors = scope.ParticipantsForRole(role);
        if (actors.Count < policy.MinimumConcurrentParticipants || actors.Count > 128)
            return new(NativeCraftingPlanStatus.Unresolved, null, null, [], "enchanting-worker-cohort-unavailable");
        var cohort = actors.OrderBy(a => a.CharacterId, StringComparer.Ordinal).Select(a =>
            new NativeCraftingRecipeAttendanceActor(a.CharacterId, stage.Workers is null ?
                "attendance-" + op.PeriodId : WorkerOccurrence("attendance", op.PeriodId, a.CharacterId))).ToArray();
        // The activity cursor prohibits overlapping intervals across stages;
        // continuity applies after the first interval of this particular stage.
        var cursor = progress.Work.ContainsKey(stage.Id) ? progress.Cursor : null;
        return planning ? NativeCraftingRecipeAttendance.Inspect(scope, policy, stage.Work, previous,
            op.Start, op.End, cursor, Attendance, stage.Id, cohort) :
            NativeCraftingRecipeAttendance.Claim(scope, policy, stage.Work, previous,
                op.Start, op.End, cursor, Attendance, stage.Id, cohort);
    }

    private static string WorkerOccurrence(string prefix, string period, string actor) =>
        prefix + "-" + Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { period, actor })));

    private static NativeCraftingStep? QualifyWorkers(NativeCraftingScope scope,
        NativeEnchantingStage stage, NativeEnchantingWorkOperation op)
    {
        if (stage.Workers is null) return null;
        var workers = scope.ParticipantsForRole(WorkerRole);
        if (workers.Count < stage.Workers.MinimumConcurrentParticipants || workers.Count > 128)
            return Stop("enchanting-worker-cohort-unavailable");
        var requests = new List<NativeCraftingInput>();
        foreach (var worker in workers)
        {
            var occurrence = WorkerOccurrence("worker", op.PeriodId, worker.CharacterId);
            var binding = new NativeCraftingInputBinding(WorkerRole, worker.CharacterId, Context: new(
                MechanicalContext: JsonSerializer.SerializeToElement(new {
                    recipe = scope.Recipe!.Reference, activity = scope.Context.ActivityId,
                    operation = scope.OperationId, scope.Invocation.Id, stage = stage.Id,
                    worker.StateRevision, op.PeriodId, op.Start, op.End
                })));
            var evidence = scope.GetInput(WorkerQualification, occurrence, binding);
            if (evidence is null)
            {
                if (scope.InputOccurrences(WorkerQualification).Any(i => i.OccurrenceId == occurrence) ||
                    scope.IsInputOccurrenceCommitted(WorkerQualification, occurrence))
                    return Stop("enchanting-worker-qualification-invalid");
                requests.Add(new(WorkerQualification, "verified-worker-qualification",
                    OccurrenceId: occurrence, Binding: binding));
                continue;
            }
            if (evidence.Origin != NativeCraftingInputOrigin.VerifiedEvent ||
                evidence.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return Stop("enchanting-worker-qualification-invalid");
            if (!evidence.Value.GetBoolean())
                return Stop("enchanting-worker-ineligible", NativeCraftingPlanStatus.Ineligible);
        }
        return requests.Count == 0 ? null :
            new(NativeCraftingPlanStatus.NeedsInput, "enchanting-worker-qualification-required", [], [], requests);
    }

    private static object StageCheckContext(NativeCraftingScope scope, NativeEnchantingStage stage,
        NativeEnchantingWorkOperation op, NativeEnchantingSelection selection) => new {
            recipe = scope.Recipe!.Reference, activity = scope.Context.ActivityId,
            operation = scope.OperationId, scope.ParticipantsForRole(Role).Single().StateRevision,
            op, stage.Check!.SkillId, stage.Check.Dc, selection.Ability, selection.CastingContextId
        };

    private static bool InspectFailedPass(NativeCraftingScope scope, NativeEnchantingStage stage,
        NativeEnchantingWorkOperation op, NativeEnchantingSelection selection)
    {
        if (stage.Check is not { } check) return false;
        var actor = scope.ParticipantsForRole(Role).Single();
        var definition = new NativeCraftingRecipeCheckDefinition("enchanting-pass", Check, Role, new("enchanting-skill"));
        var input = NativeCraftingRecipeChecks.Inspect(scope, definition, "period-" + op.PeriodId, actor.CharacterId,
            JsonSerializer.SerializeToElement(StageCheckContext(scope, stage, op, selection)));
        if (input is null || !NativeCraftingRecipeDefinitionCodec.TryRead<NativeEnchantingRoll>(input.Value, out var roll) || roll is null)
            return false;
        var total = NativeEnchantingChecks.Total(scope.Catalog, actor, check.SkillId, selection.Ability,
            roll.Mode, roll.First, roll.Second, roll.AdditionalModifier);
        return total is int value && value < check.Dc;
    }

    private static NativeCraftingStep? ResolvePassCheck(NativeCraftingScope scope,
        NativeEnchantingCheckProfile check, string occurrence, object mechanical,
        NativeEnchantingSelection selection)
    {
        var actor = scope.ParticipantsForRole(Role).Single();
        var definition = new NativeCraftingRecipeCheckDefinition("enchanting-pass", Check, Role, new("enchanting-skill"));
        var context = JsonSerializer.SerializeToElement(mechanical);
        var input = NativeCraftingRecipeChecks.Claim(scope, definition, occurrence, actor.CharacterId, context);
        if (input is null)
        {
            var required = NativeCraftingRecipeChecks.Request(scope, definition, occurrence, actor.CharacterId, context);
            return required is null || scope.InputOccurrences(Check).Any(i => i.OccurrenceId == occurrence) ||
                scope.IsInputOccurrenceCommitted(Check, occurrence) ? Stop("enchanting-pass-check-invalid") :
                new(NativeCraftingPlanStatus.NeedsInput, "enchanting-pass-check-required", [], [], [required]);
        }
        if (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeEnchantingRoll>(input.Value, out var roll) || roll is null)
            return Stop("enchanting-pass-roll-unresolved");
        var total = NativeEnchantingChecks.Total(scope.Catalog, actor, check.SkillId, selection.Ability,
            roll.Mode, roll.First, roll.Second, roll.AdditionalModifier);
        if (total is null) return Stop("enchanting-pass-check-unresolved");
        return total < check.Dc ? Stop("enchanting-pass-check-failed", NativeCraftingPlanStatus.Ineligible) : null;
    }

    private NativeCraftingStep ResolveWork(NativeCraftingScope scope, NativeEnchantingRecipeProfile profile,
        NativeEnchantingSelection selection, NativeEnchantingWorkOperation op)
    {
        var progress = ReadProgress(scope, profile, selection);
        if (progress is null || !ValidNext(scope, profile, op, progress))
            return Stop("enchanting-progress-unresolved");
        if (op.Abandon)
        {
            var abandoningActor = scope.ParticipantsForRole(Role).Single();
            var context = new { recipe = scope.Recipe!.Reference, activity = scope.Context.ActivityId,
                revision = scope.Context.Activity!.Revision, operation = scope.OperationId, abandoningActor.StateRevision, op, progress };
            var abandonBinding = new NativeCraftingInputBinding(Role, abandoningActor.CharacterId, Context: new(
                MechanicalContext: JsonSerializer.SerializeToElement(context)));
            var abandonOccurrence = "abandon-" + op.PeriodId;
            var input = scope.GetInput(Abandonment, abandonOccurrence, abandonBinding);
            if (input is null)
                return scope.InputOccurrences(Abandonment).Any(i => i.OccurrenceId == abandonOccurrence) ||
                    scope.IsInputOccurrenceCommitted(Abandonment, abandonOccurrence) ? Stop("enchanting-abandonment-evidence-invalid") :
                    new(NativeCraftingPlanStatus.NeedsInput, "enchanting-abandonment-confirmation-required", [], [],
                        [new(Abandonment, "abandonment-confirmation", OccurrenceId: abandonOccurrence, Binding: abandonBinding)]);
            if (input.Origin != NativeCraftingInputOrigin.VerifiedChoice || input.Value.ValueKind != JsonValueKind.True)
                return Stop("enchanting-abandonment-unverified");
            var gate = EvaluateDue(scope, Checkpoints(scope, op.PeriodId, null, false, NativeCraftingCompletionKind.Activity));
            if (gate is not null) return gate;
            return new(NativeCraftingPlanStatus.Resolved, "enchanting-abandoned", [], [], [],
                ActivityUpdate: new("abandoned", 1, NativeCraftingRecipeDefinitionCodec.Encode(progress with {
                    Periods = [.. progress.Periods, op.PeriodId] })),
                Completion: NativeCraftingCompletionKind.Activity);
        }
        if (op.StageId is null)
        {
            var terminal = TerminalBoundary(scope);
            var gate = EvaluateDue(scope, Checkpoints(scope, op.PeriodId, null, false, terminal));
            if (gate is not null) return gate;
            var result = ResolveProduction(scope);
            return result.Status == NativeCraftingPlanStatus.Resolved
                ? AttachProgress(scope, result, progress with { Periods = [.. progress.Periods, op.PeriodId] }, true, terminal)
                : result;
        }
        var stage = profile.Stages!.Single(s => s.Id == op.StageId);
        var actor = scope.ParticipantsForRole(Role).Single();
        var binding = new NativeCraftingInputBinding(Role, actor.CharacterId, Context: new(
            MechanicalContext: JsonSerializer.SerializeToElement(new { recipe = scope.Recipe!.Reference,
                activity = scope.Context.ActivityId, revision = scope.Context.Activity?.Revision,
                operation = scope.OperationId, actor.StateRevision, op })));
        var occurrence = "window-" + op.PeriodId;
        var window = scope.GetInput(Window, occurrence, binding);
        if (window is null)
            return scope.InputOccurrences(Window).Any(i => i.OccurrenceId == occurrence) ||
                scope.IsInputOccurrenceCommitted(Window, occurrence) ? Stop("enchanting-window-invalid") :
                new(NativeCraftingPlanStatus.NeedsInput, "enchanting-window-required", [], [],
                    [new(Window, "verified-work-window", OccurrenceId: occurrence, Binding: binding)]);
        if (window.Origin != NativeCraftingInputOrigin.VerifiedEvent || window.Value.ValueKind != JsonValueKind.True)
            return Stop("enchanting-window-unverified");
        var workerGate = QualifyWorkers(scope, stage, op);
        if (workerGate is not null) return workerGate;
        var work = Work(scope, stage, op, progress, false);
        if (work.Status == NativeCraftingPlanStatus.NeedsInput)
            return new(work.Status, "enchanting-attendance-required", [], [], work.RequiredInputs);
        if (work.Status != NativeCraftingPlanStatus.Resolved || work.Work?.Amount is not { } amount)
            return Stop(work.Issue ?? "enchanting-work-unresolved");
        var restart = false;
        if (stage.Check is { } check)
        {
            var gate = ResolvePassCheck(scope, check, "period-" + op.PeriodId,
                StageCheckContext(scope, stage, op, selection), selection);
            if (gate is not null)
            {
                if (gate.Status != NativeCraftingPlanStatus.Ineligible ||
                    stage.FailedCheckDisposition != NativeEnchantingFailedCheckDisposition.ConsumePeriodCostsAndRestartStage)
                    return gate;
                restart = true;
            }
        }
        var complete = !restart && work.Work.TargetsMet;
        var boundary = complete ? NativeCraftingCompletionKind.Stage : NativeCraftingCompletionKind.Operation;
        var failure = EvaluateDue(scope, Checkpoints(scope, op.PeriodId, stage.Id, complete, boundary));
        if (failure is not null) return failure;
        var pools = NativeCraftingRecipePools.Plan(scope, stage.PeriodPools, op.Pools);
        if (pools.Status != NativeCraftingPlanStatus.Resolved)
            return Stop(pools.Issue ?? "enchanting-period-cost-unresolved", pools.Status);
        var requirements = (stage.PeriodMaterials ?? []).Concat(complete ?
            stage.CompletionMaterials ?? [] : []).ToArray();
        // A failed attempted completion does not spend completion-only costs.
        // The original selected allocation remains bound to the failed roll.
        var allocations = restart ? (op.Materials ?? []).Where(m => m is null ||
            !(stage.CompletionMaterials ?? []).Any(r => r.Id == m.RequirementId)).ToArray() : op.Materials ?? [];
        var material = PlanMaterials(scope, requirements, allocations, "period-" + op.PeriodId, out var materialInteraction);
        if (materialInteraction is not null) return materialInteraction;
        if (material.Status != NativeCraftingPlanStatus.Resolved)
            return Stop(material.Issue ?? "enchanting-stage-material-unresolved", material.Status);
        // Essence governs final production or historical allowance; do not
        // consume it during a stage without an authored persistence policy.
        // Stage-only expenditures do not have a destination property projection.
        if (material.Materials.Any(m => !m.Reusable &&
            (NativeCraftingEssenceIdentity.NativePotency(scope.Catalog, m.Definition) is not null ||
             (selection.Target is { } target && m.Allocation.ProducerInvocationId is null &&
                m.Allocation.MaterialId == target.HoldingId) ||
             (selection.ProvisionalTarget is { } provisional &&
                m.Allocation.ProducerInvocationId == provisional.ProducerInvocationId &&
                (provisional.PlannedProducerRecipe is not null ||
                    m.Allocation.MaterialId == provisional.ProductId)) ||
             (m.Product is { } source && source.Properties.Count != 0))))
            return Stop("enchanting-stage-material-disposition-unresolved");
        var disposition = ResolveMaterialHistoryDisposition(scope, material, "period-" + op.PeriodId);
        if (disposition is not null) return disposition;
        var nextWork = progress.Work.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        if (restart) nextWork.Remove(stage.Id);
        else nextWork[stage.Id] = amount;
        var next = progress with { Work = nextWork, Cursor = op.End,
            Periods = [.. progress.Periods, op.PeriodId],
            Completed = complete ? [.. progress.Completed, stage.Id] : progress.Completed };
        return AttachProgress(scope, new(NativeCraftingPlanStatus.Resolved,
            restart ? "enchanting-stage-restarted" : "enchanting-work-credited",
            material.Resources, [], [], PoolSpends: pools.Spends, IntermediateUses: material.IntermediateUses),
            next, false, boundary);
    }
}
