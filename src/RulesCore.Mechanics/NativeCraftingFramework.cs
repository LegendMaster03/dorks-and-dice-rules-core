using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>In-process orchestration only; the owner atomically applies a plan.
/// A composed invocation never receives its own operation or commit boundary.</summary>
public sealed class NativeCraftingFramework
{
    // Routing describes the approved architecture, not implemented capabilities.
    // No registered handler means unavailable; deferred routes cannot execute.
    public static IReadOnlyList<NativeCraftingRoute> Routes { get; } = Array.AsReadOnly<NativeCraftingRoute>([
        new("manufacturing", NativeCraftingSubsystem.Manufacturing, false),
        new("forging", NativeCraftingSubsystem.Manufacturing, false),
        new("salvaging", NativeCraftingSubsystem.Manufacturing, true),
        new("enchanting", NativeCraftingSubsystem.Enchanting, false),
        new("disenchanting", NativeCraftingSubsystem.Enchanting, true),
        new("recipe-cooking", NativeCraftingSubsystem.Cooking, false),
        new("wild-cooking", NativeCraftingSubsystem.Cooking, false)
    ]);
    private readonly NativeCatalogSnapshot _catalog;
    private readonly INativeCraftingAuthority _authority;
    private readonly Dictionary<string, INativeCraftingProcedure> _procedures;

    public NativeCraftingFramework(NativeCatalogSnapshot catalog, INativeCraftingAuthority authority,
        IEnumerable<INativeCraftingProcedure> procedures)
    {
        _catalog = catalog;
        _authority = authority;
        _procedures = procedures.ToDictionary(p => p.Descriptor.Id, StringComparer.Ordinal);
    }

    public NativeCraftingPlan Resolve(NativeCraftingRequest request)
    {
        NativeCraftingPlan Stop(NativeCraftingPlanStatus status, string reason) =>
            new(1, request, null, status, reason, [], [], [], []);
        if (request.RulesetId != _catalog.RulesetId || request.Fingerprint != _catalog.Fingerprint ||
            !Id(request.CharacterId) || !Id(request.RecipeId) || !Id(request.RecipeRevision) ||
            (request.ActivityId is not null && !Id(request.ActivityId)) || request.StateRevision < 0 ||
            request.OperationId == Guid.Empty)
            return Stop(NativeCraftingPlanStatus.Unresolved, "invalid-or-stale-request");
        var context = _authority.Load(request);
        if (context is null || context.CharacterId != request.CharacterId ||
            context.RulesetId != request.RulesetId || context.Fingerprint != request.Fingerprint ||
            !Id(context.AuthorityEvidenceId))
            return Stop(NativeCraftingPlanStatus.Unresolved, "authority-unavailable");
        if (context.CommittedOperations.Contains(request.OperationId))
            return Stop(NativeCraftingPlanStatus.AlreadyCommitted, "operation-already-committed");
        if (context.StateRevision != request.StateRevision || context.ActivityId != request.ActivityId)
            return Stop(NativeCraftingPlanStatus.Unresolved, "state-revision-mismatch");

        if (context.Participants.Any(p => !Id(p.Key) || !Id(p.Value.CharacterId) ||
            p.Value.StateRevision < 0 || p.Value.Character.RulesetId != request.RulesetId ||
            p.Value.Character.Fingerprint != request.Fingerprint ||
            (p.Value.CharacterId == request.CharacterId && p.Value.StateRevision != request.StateRevision)))
            return Stop(NativeCraftingPlanStatus.Unresolved, "participant-context-mismatch");
        if (context.Inputs is { } inputs && (inputs.Count > 512 ||
            inputs.Any(i => !Id(i.InvocationId) || !Id(i.Key) || !Id(i.EvidenceId) ||
                !Enum.IsDefined(i.Origin) || i.Value.ValueKind == System.Text.Json.JsonValueKind.Undefined) ||
            inputs.Select(i => (i.InvocationId, i.Key)).Distinct().Count() != inputs.Count))
            return Stop(NativeCraftingPlanStatus.Unresolved, "input-evidence-invalid");
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var active = new HashSet<string>(StringComparer.Ordinal);
        var evidence = new List<NativeCraftingInvocationEvidence>();
        var uses = new List<NativeCraftingResourceUse>();
        var pending = new List<NativeCraftingInput>();
        var failure = (NativeCraftingStep?)null;
        NativeCraftingStep Fail(string reason, NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved)
        {
            var result = new NativeCraftingStep(status, reason, [], [], []);
            failure ??= result;
            return result;
        }

        NativeCraftingStep Invoke(NativeCraftingInvocation invocation,
            NativeCraftingProcedureDescriptor? parent)
        {
            if (failure is not null) return failure;
            if (!Id(invocation.Id) || !Id(invocation.RecipeId) || !Id(invocation.RecipeRevision) ||
                visited.Count >= 128 || active.Count >= 16 || !visited.Add(invocation.Id))
                return Fail("duplicate-or-excessive-invocation");
            var recipe = _authority.GetRecipe(context, invocation.RecipeId);
            if (recipe is null || !ReferenceValid(recipe.Reference) ||
                recipe.Reference.DefinitionId != invocation.RecipeId || recipe.Reference.Revision != invocation.RecipeRevision ||
                !_procedures.TryGetValue(recipe.ProcedureId, out var procedure))
                return Fail("recipe-or-procedure-unavailable");
            var descriptor = procedure.Descriptor;
            var route = Routes.SingleOrDefault(r => r.ProcedureId == recipe.ProcedureId);
            if (route is null || route.Deferred || route.Subsystem != descriptor.Subsystem)
                return Fail("unsupported-procedure-route");
            if (parent is null && descriptor.Execution == NativeCraftingExecutionKind.Persistent && request.ActivityId is null)
                return Fail("persistent-activity-id-required");
            if (descriptor.RequiredParticipantRoles?.Any(role => !descriptor.ParticipantRoles.Contains(role) ||
                !context.Participants.ContainsKey(role)) == true)
                return Fail("required-participant-unavailable");
            if (parent is not null && !parent.ChildProcedures.Contains(descriptor.Id))
                return Fail("composition-not-permitted");
            if (!active.Add(descriptor.Id))
                return Fail("circular-composition");
            try
            {
                if (recipe.Requirements.Count > 128 || recipe.Parameters.Count > 128 ||
                    recipe.Parameters.Keys.Any(k => !descriptor.ParameterKeys.Contains(k)) ||
                    recipe.Requirements.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != recipe.Requirements.Count)
                    return Fail("unsupported-recipe-mechanics");
                var substitutions = invocation.Substitutions ??
                    new Dictionary<string, string>(StringComparer.Ordinal);
                if (substitutions.Keys.Any(k => !recipe.Requirements.Any(r => r.Id == k)) ||
                    (parent is null && substitutions.Count != 0))
                    return Fail("invalid-substitution");
                var scope = new NativeCraftingScope(_catalog, context, recipe, invocation, descriptor,
                    child => Invoke(child, descriptor));
                var requirementEvidence = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var requirement in recipe.Requirements)
                {
                    var selected = requirement.Default;
                    if (!Id(requirement.Id) || !descriptor.RequirementKeys.Contains(selected.MechanicKey))
                        return Fail("unsupported-requirement");
                    if (substitutions.TryGetValue(requirement.Id, out var alternative))
                    {
                        if (!descriptor.SubstitutableRequirementKeys.Contains(selected.MechanicKey) ||
                            requirement.Alternatives is null ||
                            !requirement.Alternatives.TryGetValue(alternative, out var replacement))
                            return Fail("substitution-not-permitted");
                        selected = replacement;
                    }
                    if (!descriptor.RequirementKeys.Contains(selected.MechanicKey) ||
                        !descriptor.ParticipantRoles.Contains(selected.ParticipantRole) ||
                        !Id(selected.SubjectId) || selected.MinimumRanks < 0)
                        return Fail("unsupported-requirement");
                    if (!context.Participants.TryGetValue(selected.ParticipantRole, out var participant) ||
                        participant.Character.RulesetId != request.RulesetId ||
                        participant.Character.Fingerprint != request.Fingerprint ||
                        !Id(participant.CharacterId) || participant.StateRevision < 0)
                        return Fail("participant-unavailable");
                    NativeCraftingRequirementDecision decision;
                    if (selected.MechanicKey == "competency")
                    {
                        if (participant.Competencies.Values.Any(v => v.Ranks < 0))
                            return Fail("invalid-competency-evidence");
                        var result = NativeCompetencyTraining.CheckPrerequisite(_catalog,
                            participant.Competencies, new(selected.SubjectId, selected.MinimumRanks,
                                selected.RequiresProficiency));
                        decision = new(result.Satisfied, context.AuthorityEvidenceId);
                    }
                    else
                        decision = procedure.EvaluateRequirement(scope, selected);
                    if (decision.Satisfied is null || !Id(decision.EvidenceId))
                        return Fail("requirement-unresolved");
                    if (decision.Satisfied == false)
                        return Fail("requirement-not-satisfied", NativeCraftingPlanStatus.Ineligible);
                    requirementEvidence.Add(requirement.Id, decision.EvidenceId!);
                }
                evidence.Add(new(invocation.Id, recipe.Reference, descriptor.Id,
                    substitutions.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal), requirementEvidence));
                // Composition is available only during Resolve, never while
                // evaluating requirements.
                scope.EnableComposition();
                NativeCraftingStep step;
                try { step = procedure.Resolve(scope); }
                finally { scope.DisableComposition(); }
                if (failure is not null) return failure;
                if (step.Status == NativeCraftingPlanStatus.NeedsInput)
                {
                    if (step.Resources.Count != 0 || step.Products.Count != 0 ||
                        step.NextState is not null || step.RequiredInputs.Count == 0 ||
                        step.RequiredInputs.Any(i => !descriptor.InputKeys.Contains(i.Key) || !Id(i.Kind)) ||
                        step.RequiredInputs.Select(i => i.Key).Distinct(StringComparer.Ordinal).Count() != step.RequiredInputs.Count)
                        return Fail("invalid-interaction");
                    pending.AddRange(step.RequiredInputs.Select(i => i with { Key = invocation.Id + "/" + i.Key }));
                    failure = step;
                    return step;
                }
                if (step.Status != NativeCraftingPlanStatus.Resolved)
                    return Fail(step.Outcome, step.Status == NativeCraftingPlanStatus.Ineligible
                        ? NativeCraftingPlanStatus.Ineligible : NativeCraftingPlanStatus.Unresolved);
                if (step.RequiredInputs.Count != 0 ||
                    (step.NextState is not null && (parent is not null ||
                        descriptor.Execution != NativeCraftingExecutionKind.Persistent ||
                        !descriptor.Transitions.Any(t => t.From == context.ActivityState && t.To == step.NextState))))
                    return Fail("transition-not-permitted");
                if (step.Products.Count > 128 || step.Resources.Count > 128 ||
                    step.Products.Any(p => !Id(p.ProductId) || !ReferenceValid(p.Definition) ||
                        p.Quantity <= 0 || !Enum.IsDefined(p.Kind) ||
                        !ValidProperties(p.Properties) || p.Quirks.Count > 128 ||
                        p.Quirks.Select(q => q.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != p.Quirks.Count ||
                        p.Quirks.Any(q => !Id(q.OccurrenceId) || !ReferenceValid(q.Definition) ||
                            !Id(q.OriginKind) || !Id(q.OriginId) || !ValidProperties(q.Properties)) ||
                        (p.Kind == NativeCraftingProductKind.Recovery && !Id(p.RecoverySourceId))) ||
                    step.Products.Select(p => p.ProductId).Distinct(StringComparer.Ordinal).Count() != step.Products.Count)
                    return Fail("invalid-product-or-resource");
                foreach (var use in step.Resources)
                {
                    if (!Id(use.UseId) || use.ConsumedQuantity <= 0 ||
                        use.RetainedQuantity < 0 || use.RetainedQuantity > use.ConsumedQuantity ||
                        !context.Holdings.TryGetValue(use.HoldingId, out var holding) ||
                        holding.HoldingId != use.HoldingId || !ReferenceValid(holding.Definition) ||
                        holding.AvailableQuantity < use.ConsumedQuantity ||
                        uses.Any(u => u.UseId == use.UseId))
                        return Fail("invalid-or-duplicate-resource-use");
                    // Subtract only after verifying each previous use. Avoid
                    // overflow from summing unbounded quantities.
                    var remaining = holding.AvailableQuantity;
                    foreach (var previous in uses.Where(u => u.HoldingId == use.HoldingId))
                        remaining -= previous.ConsumedQuantity;
                    if (use.ConsumedQuantity > remaining)
                        return Fail("insufficient-composed-resources");
                    uses.Add(use);
                }
                return step;
            }
            finally { active.Remove(descriptor.Id); }
        }

        var root = Invoke(new("root", request.RecipeId, request.RecipeRevision), null);
        var result = failure ?? root;
        var resolved = result.Status == NativeCraftingPlanStatus.Resolved;
        // Only the root chooses which child/intermediate products become
        // persistent. Child resource uses are included once automatically.
        return new(1, request, context.AuthorityEvidenceId, result.Status, result.Outcome,
            evidence.ToArray(), resolved ? uses.ToArray() : [],
            resolved ? root.Products.ToArray() : [],
            result.Status == NativeCraftingPlanStatus.NeedsInput ? pending.ToArray() : [],
            context.ActivityState, resolved ? root.NextState : null,
            context.Participants.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => new NativeCraftingParticipantRevision(p.Key, p.Value.CharacterId, p.Value.StateRevision)).ToArray());
    }

    private static bool ValidProperties(IReadOnlyList<NativeCraftingProperty> properties) =>
        properties.Count <= 128 && properties.Select(p => p.PropertyId).Distinct(StringComparer.Ordinal).Count() == properties.Count &&
        properties.All(p => Id(p.PropertyId) && ReferenceValid(p.Definition) && Id(p.SourceOccurrenceId));
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 200;
    private static bool ReferenceValid(NativeCraftingReference? value) =>
        value is not null && Id(value.DefinitionId) && Id(value.SourceId) && Id(value.Revision);
}

public sealed class NativeCraftingScope
{
    private readonly Func<NativeCraftingInvocation, NativeCraftingStep> _invoke;
    private bool _compositionEnabled;
    private readonly NativeCraftingProcedureDescriptor _descriptor;
    internal NativeCraftingScope(NativeCatalogSnapshot catalog, NativeCraftingVerifiedContext context,
        NativeCraftingRecipe recipe, NativeCraftingInvocation invocation,
        NativeCraftingProcedureDescriptor descriptor, Func<NativeCraftingInvocation, NativeCraftingStep> invoke)
    {
        Catalog = catalog;
        Context = context;
        Recipe = recipe;
        Invocation = invocation;
        _invoke = invoke;
        _descriptor = descriptor;
    }

    public NativeCatalogSnapshot Catalog { get; }
    public NativeCraftingVerifiedContext Context { get; }
    public NativeCraftingRecipe Recipe { get; }
    public NativeCraftingInvocation Invocation { get; }
    public NativeCraftingVerifiedInput? GetInput(string key) => _descriptor.InputKeys.Contains(key)
        ? Context.Inputs?.SingleOrDefault(i => i.InvocationId == Invocation.Id && i.Key == key) : null;
    internal void EnableComposition() => _compositionEnabled = true;
    internal void DisableComposition() => _compositionEnabled = false;
    public NativeCraftingStep Invoke(NativeCraftingInvocation child) =>
        _compositionEnabled ? _invoke(child) :
            throw new InvalidOperationException("Composition is only available during procedure resolution.");
}
