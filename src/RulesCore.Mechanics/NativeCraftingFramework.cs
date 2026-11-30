using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Pure native orchestration. The owner atomically applies the one root plan.</summary>
public sealed class NativeCraftingFramework
{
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
    private readonly Dictionary<string, NativeCraftingRoute> _routes;

    // Additional native routes require explicit trusted registration; existing
    // routes (including deferred ones) can not be overridden.
    public NativeCraftingFramework(NativeCatalogSnapshot catalog, INativeCraftingAuthority authority,
        IEnumerable<INativeCraftingProcedure> procedures, IEnumerable<NativeCraftingRoute>? additionalRoutes = null)
    {
        _catalog = catalog;
        _authority = authority;
        _procedures = procedures.ToDictionary(p => p.Descriptor.Id, StringComparer.Ordinal);
        _routes = Routes.Concat(additionalRoutes ?? []).ToDictionary(p => p.ProcedureId, StringComparer.Ordinal);
    }

    public NativeCraftingPlan Resolve(NativeCraftingRequest request)
    {
        NativeCraftingPlan Stop(NativeCraftingPlanStatus status, string reason) =>
            new(2, request, null, status, reason, [], [], [], []);
        if (request.RulesetId != _catalog.RulesetId || request.Fingerprint != _catalog.Fingerprint ||
            !Id(request.CharacterId) || !SelectionValid(request.Selection) || request.StateRevision < 0 ||
            request.OperationId == Guid.Empty ||
            (request.ActivityId is not null && !Id(request.ActivityId)) ||
            (request.ActivityRevision is not null && (request.ActivityId is null || request.ActivityRevision < 0)))
            return Stop(NativeCraftingPlanStatus.Unresolved, "invalid-or-stale-request");
        var context = _authority.Load(request);
        if (context is null || context.CharacterId != request.CharacterId ||
            context.RulesetId != request.RulesetId || context.Fingerprint != request.Fingerprint ||
            !Id(context.AuthorityEvidenceId))
            return Stop(NativeCraftingPlanStatus.Unresolved, "authority-unavailable");
        if (context.CommittedOperations.Contains(request.OperationId))
            return Stop(NativeCraftingPlanStatus.AlreadyCommitted, "operation-already-committed");
        var previous = context.Activity;
        if (context.StateRevision != request.StateRevision || context.ActivityId != request.ActivityId ||
            previous?.Revision != request.ActivityRevision ||
            (previous is not null && (previous.ActivityId != request.ActivityId || previous.RulesetId != request.RulesetId ||
                previous.Fingerprint != request.Fingerprint || previous.CharacterId != request.CharacterId ||
                !Id(previous.ProcedureId) || !Id(previous.Lifecycle) || previous.Revision < 0 ||
                previous.Revision == long.MaxValue || previous.SchemaVersion < 1 || !ProgressValid(previous.Progress) ||
                previous.CommittedConsequenceIds.Count > 4096 ||
                previous.CommittedConsequenceIds.Any(x => !Id(x)) ||
                previous.CommittedConsequenceIds.Distinct(StringComparer.Ordinal).Count() != previous.CommittedConsequenceIds.Count ||
                previous.Intermediates.Count > 128 ||
                previous.Intermediates.Any(x => !Id(x.InvocationId) || !Id(x.ProcedureId) ||
                    (x.Definition is not null && !ReferenceValid(x.Definition)) || !ProductValid(x.Product) ||
                    x.Product.Kind != NativeCraftingProductKind.Intermediate ||
                    !previous.CommittedConsequenceIds.Contains(IntermediateOccurrenceId(x.InvocationId, x.Product.ProductId))) ||
                previous.Intermediates.Select(x => (x.InvocationId, x.Product.ProductId)).Distinct().Count() != previous.Intermediates.Count)))
            return Stop(NativeCraftingPlanStatus.Unresolved, "activity-or-state-revision-mismatch");
        if (context.Participants.Count > 128 || context.Roles.Count > 256 ||
            context.Participants.Any(p => p.Key != p.Value.CharacterId || !Id(p.Key) ||
                !Id(p.Value.EvidenceId) || p.Value.StateRevision < 0 ||
                p.Value.Character.RulesetId != request.RulesetId ||
                p.Value.Character.Fingerprint != request.Fingerprint ||
                (p.Key == request.CharacterId && p.Value.StateRevision != request.StateRevision)) ||
            context.Roles.Any(p => !Id(p.Role) || !context.Participants.ContainsKey(p.CharacterId)) ||
            context.Roles.Select(p => (p.Role, p.CharacterId)).Distinct().Count() != context.Roles.Count)
            return Stop(NativeCraftingPlanStatus.Unresolved, "participant-context-mismatch");
        var expected = request.ParticipantRevisions ?? [];
        if (expected.Count > 128 || expected.Select(p => p.CharacterId).Distinct(StringComparer.Ordinal).Count() != expected.Count ||
            expected.Any(p => !context.Participants.TryGetValue(p.CharacterId, out var found) || found.StateRevision != p.StateRevision) ||
            context.Participants.Values.Any(p => p.CharacterId != request.CharacterId &&
                !expected.Any(e => e.CharacterId == p.CharacterId && e.StateRevision == p.StateRevision)))
            return Stop(NativeCraftingPlanStatus.Unresolved, "participant-revision-mismatch");
        if (context.Inputs is { } inputs && (inputs.Count > 512 ||
            inputs.Any(i => !Id(i.InvocationId) || !Id(i.Key) || !Id(i.EvidenceId) ||
                !Enum.IsDefined(i.Origin) || !DataValid(i.Value)) ||
            inputs.Select(i => (i.InvocationId, i.Key)).Distinct().Count() != inputs.Count))
            return Stop(NativeCraftingPlanStatus.Unresolved, "input-evidence-invalid");
        if (context.QualificationChoices is { } choices && (choices.Count > 512 ||
            choices.Any(c => !Id(c.InvocationId) || !Id(c.RequirementId) || !Id(c.OptionId) || !Id(c.EvidenceId)) ||
            choices.Select(c => (c.InvocationId, c.RequirementId)).Distinct().Count() != choices.Count))
            return Stop(NativeCraftingPlanStatus.Unresolved, "qualification-choice-invalid");
        if (context.Contributions is { } assignments && (assignments.Count > 512 ||
            assignments.Any(a => !Id(a.InvocationId) || !Id(a.Key) || !Id(a.EvidenceId) ||
                !context.Roles.Contains(new(a.Role, a.CharacterId))) ||
            assignments.Select(a => (a.InvocationId, a.Key, a.Role, a.CharacterId)).Distinct().Count() != assignments.Count))
            return Stop(NativeCraftingPlanStatus.Unresolved, "contribution-evidence-invalid");
        var pools = context.ResourcePools ?? [];
        var spells = context.SpellExpenditures ?? [];
        var existingItems = context.ExistingItems ?? [];
        if (pools.Count > 512 || pools.Any(p => !context.Participants.ContainsKey(p.CharacterId) ||
                !Id(p.Resource.Id) || !Id(p.EvidenceId)) ||
            pools.Select(p => (p.CharacterId, p.Resource.Id)).Distinct().Count() != pools.Count ||
            spells.Count > 512 || spells.Any(s => !Id("spell-event:" + s.EventId) || !Id(s.EventId) || !Id(s.EvidenceId) ||
                !ReferenceValid(s.Spell) || s.Amount <= 0 ||
                !pools.Any(p => p.CharacterId == s.CharacterId && p.Resource.Id == s.ResourceId)) ||
            spells.Select(s => s.EventId).Distinct(StringComparer.Ordinal).Count() != spells.Count ||
            existingItems.Count > 512 || existingItems.Any(i => !Id(i.HoldingId) || i.Revision < 0 ||
                !ProductValid(i.Product) || !context.Holdings.TryGetValue(i.HoldingId, out var h) ||
                h.Definition != i.Product.Definition || h.AvailableQuantity != i.Product.Quantity) ||
            existingItems.Select(i => i.HoldingId).Distinct(StringComparer.Ordinal).Count() != existingItems.Count)
            return Stop(NativeCraftingPlanStatus.Unresolved, "consequence-context-invalid");

        var visited = new HashSet<string>(StringComparer.Ordinal);
        var active = new HashSet<string>(StringComparer.Ordinal);
        var evidence = new List<NativeCraftingInvocationEvidence>();
        var uses = new List<NativeCraftingResourceUse>();
        var poolChanges = new List<NativeCraftingPoolChange>();
        var itemChanges = new List<NativeCraftingItemChange>();
        var intermediateUses = new List<NativeCraftingIntermediateUse>();
        var intermediate = (previous?.Intermediates ?? []).ToDictionary(x => (x.InvocationId, x.Product.ProductId), x => x);
        var consequenceIds = new HashSet<string>(previous?.CommittedConsequenceIds ?? [], StringComparer.Ordinal);
        var pending = new List<NativeCraftingInput>();
        NativeCraftingExecutionKind? rootExecution = null;
        NativeCraftingStep? failure = null;
        NativeCraftingStep Fail(string reason, NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved)
        {
            var result = new NativeCraftingStep(status, reason, [], [], []);
            failure ??= result;
            return result;
        }
        NativeCraftingStep Need(string invocationId, IReadOnlyList<NativeCraftingInput> inputs)
        {
            pending.AddRange(inputs.Select(i => i with { Key = invocationId + "/" + i.Key }));
            var result = new NativeCraftingStep(NativeCraftingPlanStatus.NeedsInput, "input-required", [], [], inputs);
            failure ??= result;
            return result;
        }
        bool Claim(string id) => Id(id) && !id.StartsWith("spell-event:", StringComparison.Ordinal) &&
            consequenceIds.Count < 4096 && consequenceIds.Add(id);

        NativeCraftingStep Invoke(NativeCraftingInvocation invocation, NativeCraftingProcedureDescriptor? parent)
        {
            if (failure is not null) return failure;
            if (!Id(invocation.Id) || !SelectionValid(invocation.Selection) ||
                visited.Count >= 128 || active.Count >= 16 || !visited.Add(invocation.Id))
                return Fail("duplicate-or-excessive-invocation");
            var selection = invocation.Selection;
            NativeCraftingRecipe? recipe = null;
            if (selection.Definition is { } reference)
            {
                recipe = _authority.GetRecipe(context, reference);
                if (recipe is null || recipe.Reference != reference || !Enum.IsDefined(recipe.Kind))
                    return Fail("definition-unavailable");
            }
            var procedureId = selection.ProcedureId ?? recipe?.ProcedureId;
            if (procedureId is null || (recipe is not null && recipe.ProcedureId != procedureId) ||
                !_routes.TryGetValue(procedureId, out var route) || route.Deferred ||
                !_procedures.TryGetValue(procedureId, out var procedure))
                return Fail("procedure-unavailable-or-contradictory");
            var descriptor = procedure.Descriptor;
            if (route.Subsystem != descriptor.Subsystem || !Enum.IsDefined(descriptor.Subsystem))
                return Fail("unsupported-procedure-route");
            if (parent is not null && !parent.ChildProcedures.Contains(descriptor.Id))
                return Fail("composition-not-permitted");
            if (parent is null && invocation.Parameters is not null) return Fail("root-parameters-must-be-verified");
            if (parent is null && previous is not null &&
                (previous.ProcedureId != procedureId || previous.Definition != selection.Definition))
                return Fail("activity-definition-mismatch");
            if (!active.Add(descriptor.Id)) return Fail("circular-composition");
            try
            {
                if (descriptor.RequiredParticipantRoles?.Any(role => !descriptor.ParticipantRoles.Contains(role) ||
                    !context.Roles.Any(p => p.Role == role)) == true)
                    return Fail("required-participant-unavailable");
                var requirements = (descriptor.MandatoryRequirements ?? []).Concat(recipe?.Requirements ?? []).ToArray();
                var parameters = recipe?.Parameters;
                var configuration = parent is null ? context.Configuration : invocation.Parameters;
                if (requirements.Length > 128 ||
                    requirements.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != requirements.Length ||
                    !ParametersValid(parameters, descriptor) || !ParametersValid(configuration, descriptor))
                    return Fail("unsupported-definition-mechanics");
                if (context.Contributions?.Any(c => c.InvocationId == invocation.Id &&
                    (!descriptor.ParticipantRoles.Contains(c.Role) || descriptor.ContributionKeys?.Contains(c.Key) != true)) == true)
                    return Fail("unsupported-contribution");
                var substitutions = invocation.Substitutions ?? new Dictionary<string, string>(StringComparer.Ordinal);
                if (substitutions.Keys.Any(k => !requirements.Any(r => r.Id == k)) ||
                    (parent is null && substitutions.Count != 0))
                    return Fail("invalid-substitution");
                var scope = new NativeCraftingScope(_catalog, context, recipe, invocation, descriptor, configuration,
                    child => Invoke(child, descriptor),
                    () => intermediate.Values.ToArray());
                var execution = procedure.DetermineExecution(scope);
                if (execution is null || !Enum.IsDefined(execution.Value) ||
                    !descriptor.SupportedExecutions.Contains(execution.Value))
                    return Fail("execution-unresolved");
                if (parent is null)
                {
                    rootExecution = execution;
                    if ((execution == NativeCraftingExecutionKind.Persistent) != (request.ActivityId is not null))
                        return Fail("activity-execution-mismatch");
                }
                else if (execution == NativeCraftingExecutionKind.Persistent && rootExecution != NativeCraftingExecutionKind.Persistent)
                    return Fail("child-requires-persistent-root");

                var requirementEvidence = new Dictionary<string, string>(StringComparer.Ordinal);
                var selectedChoices = new Dictionary<string, string>(StringComparer.Ordinal);
                var choiceInputs = new List<NativeCraftingInput>();
                var invocationChoices = (context.QualificationChoices ?? []).Where(c => c.InvocationId == invocation.Id).ToArray();
                if (invocationChoices.Any(c => !requirements.Any(r => r.Id == c.RequirementId)))
                    return Fail("unknown-qualification-choice");
                foreach (var requirement in requirements)
                {
                    var selected = requirement.Default;
                    if (!Id(requirement.Id) || requirement.Id.Contains('/') || !OptionValid(selected, descriptor) ||
                        (requirement.Alternatives is { } alternatives && (alternatives.Count > 32 ||
                            alternatives.Any(a => !Id(a.Key) || a.Key == "default" || !OptionValid(a.Value, descriptor)))) ||
                        (requirement.ContextualSubstitutions is { } replacements && (replacements.Count > 32 ||
                            replacements.Any(a => !Id(a.Key) || !Id(a.Value.ParentProcedureId) ||
                                !OptionValid(a.Value.Replacement, descriptor)))))
                        return Fail("unsupported-requirement");
                    var choice = invocationChoices.SingleOrDefault(c => c.RequirementId == requirement.Id);
                    if (substitutions.TryGetValue(requirement.Id, out var substitute))
                    {
                        if (choice is not null || !descriptor.SubstitutableRequirementKeys.Contains(selected.MechanicKey) ||
                            requirement.ContextualSubstitutions is null ||
                            !requirement.ContextualSubstitutions.TryGetValue(substitute, out var replacement) ||
                            replacement.ParentProcedureId != parent?.Id)
                            return Fail("substitution-not-permitted");
                        selected = replacement.Replacement;
                    }
                    else if (requirement.Alternatives is { Count: > 0 } options)
                    {
                        if (choice is null)
                        {
                            choiceInputs.Add(new("qualification/" + requirement.Id, "qualification-choice",
                                Options: new[] { "default" }.Concat(options.Keys.Order(StringComparer.Ordinal)).ToArray()));
                            continue;
                        }
                        if (choice.OptionId != "default")
                        {
                            if (!options.TryGetValue(choice.OptionId, out var chosen)) return Fail("invalid-qualification-choice");
                            selected = chosen;
                        }
                        selectedChoices.Add(requirement.Id, choice.OptionId);
                        requirementEvidence.Add(requirement.Id + "/choice", choice.EvidenceId);
                    }
                    else if (choice is not null) return Fail("unexpected-qualification-choice");

                    var participants = scope.ParticipantsForRole(selected.ParticipantRole);
                    if (participants.Count < selected.MinimumParticipants ||
                        (selected.MaximumParticipants is int max && participants.Count > max))
                        return Fail("participant-count-not-satisfied", NativeCraftingPlanStatus.Ineligible);
                    NativeCraftingRequirementDecision decision;
                    if (selected.MechanicKey == "competency" &&
                        selected.Quantifier != NativeCraftingParticipantQuantifier.Collective)
                    {
                        if (participants.Any(p => p.Competencies.Values.Any(v => v.Ranks < 0)))
                            return Fail("invalid-competency-evidence");
                        var results = participants.Select(p => NativeCompetencyTraining.CheckPrerequisite(_catalog,
                            p.Competencies, new(selected.SubjectId, selected.MinimumRanks,
                                selected.RequiresProficiency)).Satisfied).ToArray();
                        bool? satisfied = selected.Quantifier == NativeCraftingParticipantQuantifier.All
                            ? results.Contains(false) ? false : results.Contains(null) ? null : true
                            : results.Contains(true) ? true : results.Contains(null) ? null : false;
                        decision = new(satisfied, context.AuthorityEvidenceId);
                    }
                    else decision = procedure.EvaluateRequirement(scope, selected, participants);
                    if (decision.Satisfied is null || !Id(decision.EvidenceId)) return Fail("requirement-unresolved");
                    if (decision.Satisfied == false) return Fail("requirement-not-satisfied", NativeCraftingPlanStatus.Ineligible);
                    requirementEvidence.Add(requirement.Id, decision.EvidenceId!);
                }
                if (choiceInputs.Count != 0) return Need(invocation.Id, choiceInputs);
                evidence.Add(new(invocation.Id, recipe?.Reference, descriptor.Id, execution.Value,
                    substitutions.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
                    requirementEvidence, selectedChoices,
                    (context.Contributions ?? []).Where(c => c.InvocationId == invocation.Id).ToArray(),
                    (context.Inputs ?? []).Where(i => i.InvocationId == invocation.Id && descriptor.InputKeys.Contains(i.Key)).ToArray()));
                scope.EnableComposition();
                NativeCraftingStep step;
                try { step = procedure.Resolve(scope); }
                finally { scope.DisableComposition(); }
                if (failure is not null) return failure;
                if (step.Status == NativeCraftingPlanStatus.NeedsInput)
                {
                    if (step.Resources.Count != 0 || step.Products.Count != 0 || step.ActivityUpdate is not null ||
                        step.ComposedProgress is not null || step.PoolSpends?.Count > 0 || step.ItemChanges?.Count > 0 ||
                        step.IntermediateUses?.Count > 0 || step.RequiredInputs.Count == 0 ||
                        step.RequiredInputs.Any(i => !descriptor.InputKeys.Contains(i.Key) || !Id(i.Kind)) ||
                        step.RequiredInputs.Select(i => i.Key).Distinct(StringComparer.Ordinal).Count() != step.RequiredInputs.Count)
                        return Fail("invalid-interaction");
                    return Need(invocation.Id, step.RequiredInputs);
                }
                if (step.Status != NativeCraftingPlanStatus.Resolved)
                    return Fail(step.Outcome, step.Status == NativeCraftingPlanStatus.Ineligible
                        ? NativeCraftingPlanStatus.Ineligible : NativeCraftingPlanStatus.Unresolved);
                if (step.RequiredInputs.Count != 0 ||
                    (parent is null && (execution == NativeCraftingExecutionKind.Persistent) != (step.ActivityUpdate is not null)) ||
                    (step.ActivityUpdate is { } update && (parent is not null || update.SchemaVersion < 1 ||
                        !ProgressValid(update.Progress) || !Id(update.Lifecycle) || !descriptor.Transitions.Any(t => t.From == previous?.Lifecycle && t.To == update.Lifecycle))) ||
                    (step.ComposedProgress is { } progress && (parent is null ||
                        execution != NativeCraftingExecutionKind.Persistent || !ProgressValid(progress))) ||
                    (parent is not null && execution == NativeCraftingExecutionKind.Persistent && step.ComposedProgress is null))
                    return Fail("transition-not-permitted");
                if (step.Products.Count > 128 || step.Resources.Count > 128 || step.PoolSpends?.Count > 128 ||
                    step.ItemChanges?.Count > 128 || step.IntermediateUses?.Count > 128 ||
                    step.Products.Any(p => !ProductValid(p)) ||
                    step.Products.Select(p => p.ProductId).Distinct(StringComparer.Ordinal).Count() != step.Products.Count)
                    return Fail("invalid-product-or-resource");
                foreach (var use in step.Resources)
                {
                    if (!Claim(use.UseId) || use.ConsumedQuantity <= 0 ||
                        use.RetainedQuantity < 0 || use.RetainedQuantity > use.ConsumedQuantity ||
                        !context.Holdings.TryGetValue(use.HoldingId, out var holding) ||
                        holding.HoldingId != use.HoldingId || !ReferenceValid(holding.Definition) ||
                        holding.AvailableQuantity < use.ConsumedQuantity ||
                        itemChanges.Any(i => i.HoldingId == use.HoldingId))
                        return Fail("invalid-or-duplicate-resource-use");
                    var remaining = holding.AvailableQuantity;
                    foreach (var prior in uses.Where(u => u.HoldingId == use.HoldingId)) remaining -= prior.ConsumedQuantity;
                    if (use.ConsumedQuantity > remaining) return Fail("insufficient-composed-resources");
                    uses.Add(use);
                }
                foreach (var spend in step.PoolSpends ?? [])
                {
                    var pool = pools.SingleOrDefault(p => p.CharacterId == spend.CharacterId && p.Resource.Id == spend.ResourceId);
                    if (!Claim(spend.UseId) || pool?.Resource.Current is not int current)
                        return Fail("resource-pool-unavailable");
                    var prior = poolChanges.LastOrDefault(p => p.Spend.CharacterId == spend.CharacterId &&
                        p.Spend.ResourceId == spend.ResourceId);
                    NativeCraftingSpellExpenditure? spell = null;
                    if (spend.SpellEventId is not null || pool.Resource.SpellLevel is not null)
                    {
                        spell = spells.SingleOrDefault(s => s.EventId == spend.SpellEventId &&
                            s.CharacterId == spend.CharacterId && s.ResourceId == spend.ResourceId && s.Amount == spend.Amount);
                        if (spell is null || consequenceIds.Count >= 4096 ||
                            !consequenceIds.Add("spell-event:" + spell.EventId))
                            return Fail("spell-expenditure-unverified-or-replayed");
                    }
                    var change = NativeResourceResolution.Spend(pool.Resource, prior?.Change.Current ?? current, spend.Amount);
                    if (change.Status != "resolved") return Fail("resource-expenditure-unresolved");
                    poolChanges.Add(new(spend, change, pool.EvidenceId, spell));
                }
                foreach (var change in step.ItemChanges ?? [])
                {
                    var item = existingItems.SingleOrDefault(i => i.HoldingId == change.HoldingId);
                    if (!Claim(change.ChangeId) || item is null || item.Revision != change.ExpectedRevision ||
                        !ProductValid(change.Result) || change.Result.ProductId != item.Product.ProductId ||
                        change.Result.Definition != item.Product.Definition || change.Result.Quantity != item.Product.Quantity ||
                        change.Result.Kind != item.Product.Kind || change.Result.RecoverySourceId != item.Product.RecoverySourceId ||
                        uses.Any(u => u.HoldingId == change.HoldingId) || itemChanges.Any(i => i.HoldingId == change.HoldingId))
                        return Fail("item-change-unresolved-or-duplicate");
                    itemChanges.Add(change);
                }
                foreach (var use in step.IntermediateUses ?? [])
                {
                    var key = (use.InvocationId, use.ProductId);
                    if (!Claim(use.UseId) || use.Quantity <= 0 || !intermediate.TryGetValue(key, out var product) ||
                        product.Product.Quantity < use.Quantity) return Fail("intermediate-use-unresolved-or-duplicate");
                    if (product.Product.Quantity == use.Quantity) intermediate.Remove(key);
                    else intermediate[key] = product with { Product = product.Product with { Quantity = product.Product.Quantity - use.Quantity } };
                    intermediateUses.Add(use);
                }
                foreach (var product in step.Products.Where(p => p.Kind == NativeCraftingProductKind.Intermediate))
                {
                    // Stable occurrence identity cannot be regenerated in a later
                    // operation, even after the intermediate has been consumed.
                    var id = IntermediateOccurrenceId(invocation.Id, product.ProductId);
                    if (!Claim(id) || intermediate.Count >= 128 ||
                        !intermediate.TryAdd((invocation.Id, product.ProductId),
                            new(invocation.Id, product, descriptor.Id, recipe?.Reference)))
                        return Fail("duplicate-intermediate");
                }
                return step;
            }
            finally { active.Remove(descriptor.Id); }
        }

        var root = Invoke(new("root", request.Selection), null);
        var result = failure ?? root;
        if (result.Status == NativeCraftingPlanStatus.Resolved &&
            rootExecution == NativeCraftingExecutionKind.Immediate && intermediate.Count != 0)
            result = Fail("unconsumed-intermediate-requires-persistent-root");
        if (result.Status == NativeCraftingPlanStatus.Resolved && root.Products
            .Where(p => p.Kind != NativeCraftingProductKind.Intermediate).Any(p => !Claim("product:" + p.ProductId)))
            result = Fail("duplicate-product-occurrence");
        var resolved = result.Status == NativeCraftingPlanStatus.Resolved;
        NativeCraftingActivityState? nextActivity = null;
        if (resolved && root.ActivityUpdate is { } update)
            nextActivity = new(request.ActivityId!, previous is null ? 0 : previous.Revision + 1,
                evidence[0].ProcedureId, request.Selection.Definition, update.Lifecycle, update.SchemaVersion,
                update.Progress.Clone(), consequenceIds.Order(StringComparer.Ordinal).ToArray(),
                intermediate.Values.ToArray(),
                request.RulesetId, request.Fingerprint, request.CharacterId);
        return new(2, request, context.AuthorityEvidenceId, result.Status, result.Outcome,
            evidence.ToArray(), resolved ? uses.ToArray() : [],
            resolved ? root.Products.Where(p => p.Kind != NativeCraftingProductKind.Intermediate).ToArray() : [],
            result.Status == NativeCraftingPlanStatus.NeedsInput ? pending.ToArray() : [],
            nextActivity, context.Participants.Values.OrderBy(p => p.CharacterId, StringComparer.Ordinal)
                .Select(p => new NativeCraftingParticipantRevision(p.CharacterId, p.StateRevision)).ToArray(),
            resolved ? poolChanges.ToArray() : [], resolved ? itemChanges.ToArray() : [],
            resolved ? intermediateUses.ToArray() : [],
            context.Participants.Values.OrderBy(p => p.CharacterId, StringComparer.Ordinal)
                .Select(p => new NativeCraftingParticipantEvidence(p.CharacterId, p.StateRevision, p.EvidenceId)).ToArray(),
            context.Roles.ToArray());
    }

    private static string IntermediateOccurrenceId(string invocationId, string productId) =>
        "intermediate:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(new[] { invocationId, productId })));
    private static bool ParametersValid(IReadOnlyDictionary<string, JsonElement>? values, NativeCraftingProcedureDescriptor d) =>
        values is null || (values.Count <= 128 && values.All(p => d.ParameterKeys.Contains(p.Key) && DataValid(p.Value)));
    private static bool OptionValid(NativeCraftingRequirementOption o, NativeCraftingProcedureDescriptor d) =>
        d.RequirementKeys.Contains(o.MechanicKey) && d.ParticipantRoles.Contains(o.ParticipantRole) &&
        Id(o.SubjectId) && o.MinimumRanks >= 0 && Enum.IsDefined(o.Quantifier) &&
        o.MinimumParticipants is >= 1 and <= 128 &&
        (o.MaximumParticipants is null || (o.MaximumParticipants >= o.MinimumParticipants && o.MaximumParticipants <= 128));
    private static bool ProductValid(NativeCraftingProduct p) => Id(p.ProductId) && ReferenceValid(p.Definition) &&
        p.Quantity > 0 && Enum.IsDefined(p.Kind) && ValidProperties(p.Properties) && p.Quirks.Count <= 128 &&
        p.Quirks.Select(q => q.OccurrenceId).Distinct(StringComparer.Ordinal).Count() == p.Quirks.Count &&
        p.Quirks.All(q => Id(q.OccurrenceId) && ReferenceValid(q.Definition) &&
            Id(q.OriginKind) && Id(q.OriginId) && ValidProperties(q.Properties)) &&
        (p.Kind != NativeCraftingProductKind.Recovery || Id(p.RecoverySourceId));
    private static bool ValidProperties(IReadOnlyList<NativeCraftingProperty> p) =>
        p.Count <= 128 && p.Select(x => x.PropertyId).Distinct(StringComparer.Ordinal).Count() == p.Count &&
        p.All(x => Id(x.PropertyId) && ReferenceValid(x.Definition) && Id(x.SourceOccurrenceId) &&
            (x.Value is null || DataValid(x.Value.Value)));
    private static bool ProgressValid(JsonElement value) => value.ValueKind == JsonValueKind.Object && DataValid(value);
    private static bool DataValid(JsonElement value) => value.ValueKind != JsonValueKind.Undefined && value.GetRawText().Length <= 65536;
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 200;
    private static bool ReferenceValid(NativeCraftingReference? value) =>
        value is not null && Id(value.DefinitionId) && Id(value.SourceId) && Id(value.Revision);
    private static bool SelectionValid(NativeCraftingSelection? value) => value is not null &&
        (value.ProcedureId is not null || value.Definition is not null) &&
        (value.ProcedureId is null || Id(value.ProcedureId)) &&
        (value.Definition is null || ReferenceValid(value.Definition));
}

public sealed class NativeCraftingScope
{
    private readonly Func<NativeCraftingInvocation, NativeCraftingStep> _invoke;
    private readonly Func<IReadOnlyList<NativeCraftingIntermediate>> _intermediates;
    private bool _compositionEnabled;
    private readonly NativeCraftingProcedureDescriptor _descriptor;
    internal NativeCraftingScope(NativeCatalogSnapshot catalog, NativeCraftingVerifiedContext context,
        NativeCraftingRecipe? recipe, NativeCraftingInvocation invocation, NativeCraftingProcedureDescriptor descriptor,
        IReadOnlyDictionary<string, JsonElement>? configuration, Func<NativeCraftingInvocation, NativeCraftingStep> invoke,
        Func<IReadOnlyList<NativeCraftingIntermediate>> intermediates)
    {
        Catalog = catalog; Context = context; Recipe = recipe; Invocation = invocation;
        Configuration = configuration; _descriptor = descriptor; _invoke = invoke; _intermediates = intermediates;
    }
    public NativeCatalogSnapshot Catalog { get; }
    public NativeCraftingVerifiedContext Context { get; }
    public NativeCraftingRecipe? Recipe { get; }
    public NativeCraftingInvocation Invocation { get; }
    public IReadOnlyDictionary<string, JsonElement>? Configuration { get; }
    public IReadOnlyList<NativeCraftingParticipant> ParticipantsForRole(string role) =>
        _descriptor.ParticipantRoles.Contains(role)
            ? Context.Roles.Where(r => r.Role == role).Select(r => Context.Participants[r.CharacterId]).ToArray() : [];
    public IReadOnlyList<NativeCraftingContributionAssignment> Contributors(string key) =>
        _descriptor.ContributionKeys?.Contains(key) == true
            ? (Context.Contributions ?? []).Where(c => c.InvocationId == Invocation.Id && c.Key == key).ToArray() : [];
    public IReadOnlyList<NativeCraftingIntermediate> Intermediates => _intermediates();
    public NativeCraftingVerifiedInput? GetInput(string key) => _descriptor.InputKeys.Contains(key)
        ? Context.Inputs?.SingleOrDefault(i => i.InvocationId == Invocation.Id && i.Key == key) : null;
    internal void EnableComposition() => _compositionEnabled = true;
    internal void DisableComposition() => _compositionEnabled = false;
    public NativeCraftingStep Invoke(NativeCraftingInvocation child) =>
        _compositionEnabled ? _invoke(child) : throw new InvalidOperationException("Composition is only available during resolution.");
}
