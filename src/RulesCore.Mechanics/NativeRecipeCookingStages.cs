using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RulesCore.Mechanics;

// Root configuration is independently authorized by the owning application.
// Windows are in game minutes; a verified event authenticates the exact window
// and billing period. Attendance is independently verified per participant.
public sealed record NativeRecipeCookingStageOperation(string? StageId, string PeriodId,
    long Start, long End, NativeCraftingMaterialAllocation[] Materials,
    NativeCraftingRecipePoolAllocation[] Pools, bool Abandon = false);

public sealed partial class NativeRecipeCookingProcedure
{
    private sealed record CookingProgress(string BatchId, string[] Completed, string? ActiveStage,
        NativeCraftingWorkAmount Work, long? Cursor, string[] PaidPeriods, NativeCraftingOutcome? Outcome,
        Dictionary<string, int> FailedAttempts);
    private sealed record StageContext(NativeRecipeCookingStageOperation Operation,
        NativeCraftingRecipeStageDefinition? Stage, CookingProgress Progress);
    private sealed record WorkResult(NativeCraftingPlanStatus Status, NativeCraftingWorkAmount Amount,
        bool Met, IReadOnlyList<NativeCraftingInput> Inputs);
    private sealed record CheckResult(NativeCraftingOutcome? Outcome, NativeCraftingStep? Failure);
    private static string Key(params object?[] values) => Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(values))));
    private static NativeCraftingStep Stop(string reason, NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved) =>
        new(status, reason, [], [], []);
    private static NativeCraftingStep Pending(IReadOnlyList<NativeCraftingInput> inputs) =>
        new(NativeCraftingPlanStatus.NeedsInput, "cooking-input-required", [], [], inputs);
    private static bool ValidOperation(NativeRecipeCookingStageOperation op) =>
        NativeCraftingQuirks.Id(op.PeriodId) && (op.StageId is null || NativeCraftingQuirks.Id(op.StageId)) &&
        (!op.Abandon || op.StageId is null) && op.Start >= 0 && op.End >= op.Start && op.Materials is { Length: <= 128 } &&
        op.Pools is { Length: <= 128 } && op.Materials.All(m => m is not null) && op.Pools.All(p => p is not null);

    private static NativeCraftingRecipeStageDefinition[]? ReadStages(NativeCraftingParameterResult authored)
    {
        if (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeStageDefinition[]>(
                authored.Values["stages"], out var stages) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeCheckDefinition[]>(
                authored.Values["checks"], out var finalChecks)) return null;
        if (stages!.Any(s => (s.Retry is not null && s.Failure is null) ||
            (s.Failure is not null && !(s.Checks ?? []).Any(c => c.Mechanic.Key == "cooking-gate")) ||
            s.QuirkPropagation is not null || (s.Work is null && (s.Attendance is not null || s.Pools?.Count > 0)) ||
            (s.Products ?? []).Any(p => p.Kind != NativeCraftingProductKind.Intermediate ||
                p.RecoverySourceId is not null || (p.Properties ?? []).Any(v => v.Derivation.Key == "portion-value")))) return null;
        var checks = stages.SelectMany(s => s.Checks ?? []).Concat(finalChecks!).ToArray();
        if (checks.Any(c => c.InputKey != "cooking-roll") ||
            checks.Count(c => c.Mechanic.Key == "cooking-outcome") > 1) return null;
        return stages;
    }

    private static StageContext? ReadOperation(NativeCraftingScope scope, NativeCraftingRecipeStageDefinition[] stages)
    {
        var selected = Selected(scope);
        if (!selected.Resolved || !selected.Values.TryGetValue("stageOperation", out var raw) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeRecipeCookingStageOperation>(raw, out var operation) ||
            scope.Context.Activity?.Lifecycle == "closed") return null;
        var batch = selected.Values["batchId"].GetString()!;
        var progress = new CookingProgress(batch, [], null, new(0, 0), null, [], null, new(StringComparer.Ordinal));
        if (scope.Context.Activity is { } activity)
        {
            if (activity.SchemaVersion != 2 || activity.Lifecycle != "working" ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<CookingProgress>(activity.Progress, out var saved) ||
                saved!.BatchId != batch || saved.Completed is null || saved.PaidPeriods is null ||
                saved.PaidPeriods.Length > 512 || saved.PaidPeriods.Distinct().Count() != saved.PaidPeriods.Length ||
                saved.FailedAttempts is null || saved.FailedAttempts.Any(p => !stages.Any(s => s.Id == p.Key) || p.Value is < 1 or > 32) ||
                saved.Work is null || saved.Cursor < 0 || saved.Work.ActiveLabor < 0 || saved.Work.Elapsed < 0 ||
                (saved.ActiveStage is null && saved.Work != new NativeCraftingWorkAmount(0, 0))) return null;
            progress = saved;
        }
        var ready = NativeCraftingRecipeStages.Ready(stages.Select(s =>
            new NativeCraftingRecipeStage(s.Id, s.Dependencies)).ToArray(), progress.Completed);
        if (!ready.Resolved) return null;
        if (operation!.StageId is null)
        {
            if (operation.Materials.Length != 0 || operation.Pools.Length != 0 || operation.Start != operation.End ||
                (progress.Cursor is long end && operation.Start < end)) return null;
            if (operation.Abandon)
            {
                if (scope.Context.Activity is null || Authored(scope)?.Values.ContainsKey("abandonPolicy") != true ||
                    !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingMaterialAllocation[]>(
                        selected.Values["allocations"], out var abandonAllocations) || abandonAllocations!.Length != 0) return null;
                return new(operation, null, progress);
            }
            return progress.Completed.Length == stages.Length && progress.ActiveStage is null
                ? new(operation, null, progress) : null;
        }
        if (!ready.Ready.Contains(operation.StageId) ||
            (progress.ActiveStage is not null && progress.ActiveStage != operation.StageId) ||
            (progress.Cursor is long cursor && operation.Start < cursor) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingMaterialAllocation[]>(
                selected.Values["allocations"], out var finalMaterials) || finalMaterials!.Length != 0)
            return null;
        var stage = stages.Single(s => s.Id == operation.StageId);
        if (progress.FailedAttempts.GetValueOrDefault(stage.Id) >= MaximumAttempts(stage)) return null;
        if (stage.Work is null ? operation.Start != operation.End : operation.Start >= operation.End)
            return null;
        return new(operation, stage, progress);
    }

    private static WorkResult Work(NativeCraftingScope scope, StageContext context, bool planning)
    {
        var op = context.Operation;
        var previous = context.Progress.Work;
        WorkResult Fail() => new(NativeCraftingPlanStatus.Unresolved, previous, false, []);
        if (context.Stage is null) return new(NativeCraftingPlanStatus.Resolved, previous, true, []);
        var attempt = context.Progress.FailedAttempts.GetValueOrDefault(op.StageId!);
        var windowId = Key(context.Progress.BatchId, op.StageId, attempt, op.Start, op.End, op.PeriodId);
        var binding = new NativeCraftingInputBinding(Context: new(MechanicalContext:
            JsonSerializer.SerializeToElement(new { recipe = scope.Recipe!.Reference, batch = context.Progress.BatchId,
                stage = op.StageId, attempt, start = op.Start, end = op.End, period = op.PeriodId })));
        var window = planning ? scope.InspectInput("stage-window", windowId, binding) :
            scope.GetInput("stage-window", windowId, binding);
        if (window is null)
        {
            if (scope.IsInputOccurrenceCommitted("stage-window", windowId) ||
                scope.InputOccurrences("stage-window").Any(i => i.OccurrenceId == windowId)) return Fail();
            return new(NativeCraftingPlanStatus.NeedsInput, previous, false,
                [new("stage-window", "verified-game-time-window", OccurrenceId: windowId, Binding: binding)]);
        }
        if (window.Origin != NativeCraftingInputOrigin.VerifiedEvent || window.Value.ValueKind != JsonValueKind.True)
            return Fail();
        if (context.Stage.Work is not { } target)
            return new(NativeCraftingPlanStatus.Resolved, previous, true, []);
        var policy = context.Stage.Attendance ?? new NativeCraftingRecipeAttendancePolicy("cook");
        var actors = scope.ParticipantsForRole(policy.Role)
            .Where(a => policy.ContributionKey is null || scope.Contributors(policy.ContributionKey)
                .Any(c => c.Role == policy.Role && c.CharacterId == a.CharacterId)).ToArray();
        if (actors.Any(a => !a.Competencies.TryGetValue(Cooking, out var rank) ||
                NativeCompetencyRankNames.ForRank(rank.Ranks) is null)) return Fail();
        var cohort = actors.Select(a => new NativeCraftingRecipeAttendanceActor(a.CharacterId,
            Key(windowId, a.CharacterId))).ToArray();
        var attendance = planning ?
            NativeCraftingRecipeAttendance.Inspect(scope, policy, target, previous, op.Start, op.End,
                context.Progress.ActiveStage is null ? null : context.Progress.Cursor,
                "stage-attendance", op.StageId!, cohort) :
            NativeCraftingRecipeAttendance.Claim(scope, policy, target, previous, op.Start, op.End,
                context.Progress.ActiveStage is null ? null : context.Progress.Cursor,
                "stage-attendance", op.StageId!, cohort);
        if (attendance.Status == NativeCraftingPlanStatus.NeedsInput)
            return new(attendance.Status, previous, false, attendance.RequiredInputs);
        if (attendance.Status != NativeCraftingPlanStatus.Resolved || attendance.Work?.Amount is not { } amount)
            return Fail();
        return new(NativeCraftingPlanStatus.Resolved, amount, attendance.Work.TargetsMet, []);
    }

    private static IReadOnlyList<NativeCraftingRequirementCheckpoint> Checkpoints(NativeCraftingScope scope,
        string period, string? stage, bool stageMet, NativeCraftingCompletionKind boundary)
    {
        var result = new List<NativeCraftingRequirementCheckpoint>();
        foreach (var group in scope.Requirements.Where(r => r.Phase != NativeCraftingRequirementPhase.Initiation)
            .GroupBy(r => (r.Phase, r.PhaseKey, r.CompletionBoundary)))
        {
            var (phase, key, declared) = group.Key;
            if (phase == NativeCraftingRequirementPhase.Execution && (key is null || key == "period" || key == stage))
                result.Add(new(phase, key == "period" ? Key("period", period, key) :
                    Key("execution", scope.Context.Activity?.Revision, stage, period, key), key));
            if (phase == NativeCraftingRequirementPhase.Stage && stageMet && stage is not null && key == stage)
                result.Add(new(phase, Key("stage", stage), key));
            if (phase == NativeCraftingRequirementPhase.Completion &&
                (declared == NativeCraftingCompletionKind.Operation || declared == boundary ||
                 (declared is null && boundary is NativeCraftingCompletionKind.Invocation or NativeCraftingCompletionKind.Activity)))
                result.Add(new(phase, Key("completion", scope.Context.Activity?.Revision, period, stage, declared ?? boundary), key, declared ?? boundary));
        }
        return result.Distinct().ToArray();
    }

    private static NativeCraftingStep? EvaluateCheckpoints(NativeCraftingScope scope,
        IReadOnlyList<NativeCraftingRequirementCheckpoint> checkpoints)
    {
        var outcomes = NativeCraftingRecipeRequirements.EvaluateDue(scope, checkpoints);
        var pending = outcomes.SelectMany(o => o.RequiredInputs ?? []).ToArray();
        if (pending.Length != 0) return Pending(pending);
        if (outcomes.Any(o => o.Satisfied is null)) return Stop("cooking-requirement-unresolved");
        return outcomes.Any(o => o.Satisfied == false) ? Stop("cooking-requirement-denied", NativeCraftingPlanStatus.Ineligible) : null;
    }

    private NativeCraftingStep ResolveStage(NativeCraftingScope scope, NativeCraftingRecipeStageDefinition[] stages)
    {
        var context = ReadOperation(scope, stages);
        if (context is null) return Stop("cooking-stage-operation-unresolved");
        var op = context.Operation;
        var progress = context.Progress;
        // Qualify the final destination and performer before any preparation
        // window can spend resources or commit progress. An existing activity
        // may still be explicitly abandoned if the performer loses eligibility.
        if (!op.Abandon)
        {
            var authored = Authored(scope);
            if (authored?.Resolved != true ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeProductDefinition[]>(
                    authored.Values["products"], out var destinations) ||
                destinations is not { Length: 1 })
                return Stop("cooking-destination-unresolved");
            var qualification = QualifyMeal(scope, authored, destinations[0], out _);
            if (qualification is not null) return qualification;
        }
        var work = Work(scope, context, false);
        if (work.Status == NativeCraftingPlanStatus.NeedsInput) return Pending(work.Inputs);
        if (work.Status != NativeCraftingPlanStatus.Resolved) return Stop("cooking-stage-work-unresolved");
        var checks = work.Met && context.Stage is not null ? StageChecks(scope, context, false) : new CheckResult(null, null);
        var failed = checks.Failure?.Status == NativeCraftingPlanStatus.Ineligible && context.Stage?.Failure is not null;
        if (checks.Failure is not null && !failed) return checks.Failure;
        var completed = work.Met && !failed;
        var boundary = context.Stage is null ? NativeCraftingCompletionKind.Activity :
            completed ? NativeCraftingCompletionKind.Stage : NativeCraftingCompletionKind.Operation;
        var gate = EvaluateCheckpoints(scope, Checkpoints(scope, op.PeriodId, op.StageId, completed, boundary));
        if (gate is not null) return gate;
        if (context.Stage is null)
        {
            if (op.Abandon) return Abandon(scope, progress);
            var finished = ResolveProduction(scope, progress.Outcome);
            return finished.Status != NativeCraftingPlanStatus.Resolved ? finished : finished with {
                Completion = NativeCraftingCompletionKind.Activity,
                ActivityUpdate = Update(progress, "closed")
            };
        }
        var stage = context.Stage;
        var periodKey = Key(stage.Id, op.PeriodId);
        var due = !progress.PaidPeriods.Contains(periodKey);
        var pools = NativeCraftingRecipePools.Plan(scope, due ? stage.Pools ?? [] : [], op.Pools);
        if (pools.Status != NativeCraftingPlanStatus.Resolved)
            return Stop(pools.Issue ?? "cooking-stage-pools", pools.Status);
        if (due && stage.Pools?.Count > 0)
        {
            if (progress.PaidPeriods.Length >= 512) return Stop("cooking-period-limit");
            progress = progress with { PaidPeriods = [.. progress.PaidPeriods, periodKey] };
        }
        progress = progress with { ActiveStage = stage.Id, Cursor = op.End, Work = work.Amount };
        if (!work.Met)
        {
            if (op.Materials.Length != 0) return Stop("premature-stage-materials");
            return new(NativeCraftingPlanStatus.Resolved, "cooking-stage-progress", [], [], [],
                ActivityUpdate: Update(progress, "working"), PoolSpends: pools.Spends,
                Completion: NativeCraftingCompletionKind.Operation);
        }
        if (!failed && checks.Outcome is not null)
        {
            if (progress.Outcome is not null) return Stop("duplicate-cooking-outcome");
            progress = progress with { Outcome = checks.Outcome };
        }
        var materials = NativeCraftingRecipeMaterials.Plan(scope, stage.Materials ?? [], op.Materials,
            allocation => _evidence.MaterialFacts(scope, allocation),
            binding => _evidence.ValidateMaterialQuirks(scope, binding),
            (binding, property, quirk) => _evidence.MaterialPropertyApplicable(scope, binding, property, quirk));
        if (materials.Status != NativeCraftingPlanStatus.Resolved)
            return Stop(materials.Issue ?? "cooking-stage-materials", materials.Status);
        if (materials.Materials.Any(m => m.Definition.DefinitionId.StartsWith("item.crafting-essence.", StringComparison.Ordinal)))
            return Stop("essence-must-be-expended-at-production");
        if ((!failed || stage.Failure!.Key == "consume-inputs") &&
            !QualityConsumptionAuthorized(scope, materials, Key(stage.Id, op.PeriodId,
                failed ? "failed" : "completed")))
            return Stop("cooking-quality-material-disposition-unresolved");
        if (failed)
        {
            var attempts = new Dictionary<string, int>(progress.FailedAttempts, StringComparer.Ordinal);
            attempts[stage.Id] = attempts.GetValueOrDefault(stage.Id) + 1;
            progress = progress with { FailedAttempts = attempts, ActiveStage = null, Work = new(0, 0) };
            return new(NativeCraftingPlanStatus.Resolved,
                attempts[stage.Id] < MaximumAttempts(stage) ? "cooking-stage-retry-available" : "cooking-stage-attempts-exhausted",
                stage.Failure!.Key == "retain-inputs" ? [] : materials.Resources, [], [], ActivityUpdate: Update(progress, "working"),
                PoolSpends: pools.Spends, IntermediateUses: stage.Failure.Key == "retain-inputs" ? [] : materials.IntermediateUses,
                Completion: NativeCraftingCompletionKind.Operation);
        }
        var products = new List<NativeCraftingProduct>();
        var definitions = stage.Products ?? [];
        if (definitions.Any(p => _evidence.IsPreparationProduct(scope, p) != true))
            return Stop("preparation-product-unverified");
        var projections = BuildCookingProducts(scope, materials, definitions,
            id => "prep-" + Key(progress.BatchId, stage.Id, id));
        if (projections is null) return Stop("preparation-product-unresolved");
        foreach (var built in projections.Values)
        {
            var prepared = NativeCraftingQuirks.Resolve(scope, built, NativeCraftingOutcomes.Checkless(),
                new("cooking.preparation.v1", ProcedureId, "preparation", 0, 0), [],
                built.ProductId, "quirk-selection", "quirk-secondary", establishAllowance: false);
            if (prepared.Status != NativeCraftingPlanStatus.Resolved || prepared.Product is null)
                return Stop("preparation-provenance-unresolved");
            products.Add(prepared.Product);
        }
        progress = progress with { Completed = [.. progress.Completed, stage.Id], ActiveStage = null, Work = new(0, 0) };
        return new(NativeCraftingPlanStatus.Resolved, "cooking-stage-completed", materials.Resources, products, [],
            ActivityUpdate: Update(progress, "working"), PoolSpends: pools.Spends,
            IntermediateUses: materials.IntermediateUses, Completion: NativeCraftingCompletionKind.Stage);
    }

    private static int MaximumAttempts(NativeCraftingRecipeStageDefinition stage) =>
        stage.Retry is { } retry && ProductPolicy.ResolveRetry(retry) is { Resolved: true } rule
            ? rule.Values["maximumAttempts"].GetInt32() : 1;

    private static CheckResult StageChecks(NativeCraftingScope scope, StageContext context, bool planning)
    {
        NativeCraftingOutcome? outcome = null;
        var stage = context.Stage!;
        foreach (var check in stage.Checks ?? [])
        {
            var result = ResolveCheck(scope, check, "stage:" + stage.Id,
                context.Progress.FailedAttempts.GetValueOrDefault(stage.Id), planning);
            if (result.Failure is not null) return result;
            if (result.Outcome is not null) outcome = result.Outcome;
        }
        return new(outcome, null);
    }

    private static NativeCraftingStep Abandon(NativeCraftingScope scope, CookingProgress progress)
    {
        var policy = Authored(scope)!.Values["abandonPolicy"].GetString();
        var stock = scope.Intermediates;
        return new(NativeCraftingPlanStatus.Resolved, "cooking-abandoned", [], [], [],
            ActivityUpdate: Update(progress, "closed"),
            IntermediateUses: policy == "discard-intermediates" ? stock.Select(i =>
                new NativeCraftingIntermediateUse("discard-" + Key(i.InvocationId, i.Product.ProductId),
                    i.InvocationId, i.Product.ProductId, i.Product.Quantity)).ToArray() : [],
            IntermediateTransfers: policy == "preserve-intermediates" ? stock.Select(i =>
                new NativeCraftingIntermediateTransfer("preserve-" + Key(i.InvocationId, i.Product.ProductId),
                    i.InvocationId, i.Product.ProductId, i.Product.Quantity,
                    "preserved-" + Key(progress.BatchId, i.InvocationId, i.Product.ProductId))).ToArray() : [],
            Completion: NativeCraftingCompletionKind.Activity);
    }

    private static NativeCraftingActivityUpdate Update(CookingProgress progress, string lifecycle) =>
        new(lifecycle, 2, NativeCraftingRecipeDefinitionCodec.Encode(progress));

    private static CheckResult ResolveCheck(NativeCraftingScope scope, NativeCraftingRecipeCheckDefinition check,
        string stage, int attempt, bool planning = false)
    {
        CheckResult Fail(string reason, NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved) =>
            new(null, Stop(reason, status));
        var parameters = ProductPolicy.ResolveCheck(check);
        if (parameters is null) return Fail("cooking-check-definition-unresolved");
        var dc = parameters.Values["dc"].GetInt32();
        var ability = parameters.Values["ability"].GetString()!;
        var actors = scope.ParticipantsForRole(check.ParticipantRole);
        if (check.ContributionKey is { } key)
            actors = actors.Where(a => scope.Contributors(key).Any(c =>
                c.Role == check.ParticipantRole && c.CharacterId == a.CharacterId)).ToArray();
        if (actors.Count != 1) return Fail("cooking-check-performer-unresolved");
        var actor = actors[0];
        var batch = Selected(scope).Values["batchId"].GetString();
        var mechanical = JsonSerializer.SerializeToElement(new {
            recipe = scope.Recipe!.Reference, batch, check = check.Id, stage, attempt, dc, ability, competency = Cooking
        });
        var occurrence = Key(batch, stage, attempt, check.Id);
        var binding = NativeCraftingCheckEvidence.Binding(scope, check.ParticipantRole, actor.CharacterId, check.ContributionKey, mechanical);
        var input = binding is null ? null : planning ? NativeCraftingCheckEvidence.Inspect(scope, check.InputKey, occurrence, binding) :
            NativeCraftingCheckEvidence.Claim(scope, check.InputKey, occurrence, binding);
        if (input is null)
        {
            if (scope.InputOccurrences(check.InputKey).Any(i => i.OccurrenceId == occurrence))
                return Fail("cooking-check-evidence-mismatch");
            var required = binding is null ? null : NativeCraftingCheckEvidence.Request(check.InputKey, occurrence, binding);
            return required is null ? Fail("cooking-check-performer-unresolved") : new(null, Pending([required]));
        }
        if (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeRecipeCookingRoll>(input.Value, out var roll) ||
            NativeRecipeCookingChecks.Total(scope.Catalog, actor, ability, roll!) is not int total)
            return Fail("cooking-check-unresolved");
        if (check.Mechanic.Key == "cooking-gate")
            return total < dc ? Fail("cooking-gate-failed", NativeCraftingPlanStatus.Ineligible) : new(null, null);
        var policy = NativeRecipeCookingPolicy.GraduatedOutcomes;
        if (Authored(scope)?.Values.TryGetValue("outcomeBands", out var configured) == true)
        {
            if (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingOutcomeBand[]>(configured, out var bands))
                return Fail("cooking-outcome-policy-unresolved");
            policy = bands!;
        }
        var outcome = NativeCraftingOutcomes.Resolve(total, dc, policy);
        return outcome is null ? Fail("cooking-outcome-unresolved") : new(outcome, null);
    }
}
