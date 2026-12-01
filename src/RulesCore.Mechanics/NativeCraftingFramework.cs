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
            new(7, request, null, status, reason, [], [], [], []);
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
        if (previous?.CommittedConsequenceIds.Count > 4096 || previous?.RequirementReceipts?.Count > 4096)
            return Stop(NativeCraftingPlanStatus.Unresolved, "persistent-ledger-limit");
        if (context.StateRevision != request.StateRevision || context.ActivityId != request.ActivityId ||
            previous?.Revision != request.ActivityRevision ||
            (previous is not null && (previous.ActivityId != request.ActivityId || previous.RulesetId != request.RulesetId ||
                previous.Fingerprint != request.Fingerprint || previous.CharacterId != request.CharacterId ||
                !Id(previous.ProcedureId) || !Id(previous.Lifecycle) || previous.Revision < 0 ||
                previous.Revision == long.MaxValue || previous.SchemaVersion < 1 || !ProgressValid(previous.Progress) ||
                previous.CommittedConsequenceIds.Count > 4096 || !ReceiptsValid(previous.RequirementReceipts, previous.CommittedConsequenceIds) ||
                previous.CommittedConsequenceIds.Any(x => !Id(x)) ||
                previous.CommittedConsequenceIds.Distinct(StringComparer.Ordinal).Count() != previous.CommittedConsequenceIds.Count ||
                previous.Intermediates.Count > 128 ||
                previous.Intermediates.Any(x => !Id(x.InvocationId) || !Id(x.ProcedureId) ||
                    (x.Definition is not null && !ReferenceValid(x.Definition)) || !ProductValid(x.Product) ||
                    x.Product.Kind != NativeCraftingProductKind.Intermediate ||
                    previous.CommittedConsequenceIds.Contains("product:" + x.Product.ProductId) ||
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
        var roleScopes = context.InvocationRoles ?? [];
        if (roleScopes.Count > 512 ||
            roleScopes.Any(s => !Id(s.InvocationId) || !Id(s.Role) || !Id(s.EvidenceId) ||
                !Enum.IsDefined(s.Kind) || s.CharacterIds is null || s.CharacterIds.Count > 128 ||
                (s.Kind != NativeCraftingRoleScopeKind.Explicit && s.CharacterIds.Count != 0) ||
                s.CharacterIds.Distinct(StringComparer.Ordinal).Count() != s.CharacterIds.Count ||
                s.CharacterIds.Any(id => !context.Participants.ContainsKey(id))) ||
            roleScopes.Select(s => (s.InvocationId, s.Role)).Distinct().Count() != roleScopes.Count)
            return Stop(NativeCraftingPlanStatus.Unresolved, "invocation-role-evidence-invalid");
        var expected = request.ParticipantRevisions ?? [];
        if (expected.Count > 128 || expected.Select(p => p.CharacterId).Distinct(StringComparer.Ordinal).Count() != expected.Count ||
            expected.Any(p => !context.Participants.TryGetValue(p.CharacterId, out var found) || found.StateRevision != p.StateRevision) ||
            context.Participants.Values.Any(p => p.CharacterId != request.CharacterId &&
                !expected.Any(e => e.CharacterId == p.CharacterId && e.StateRevision == p.StateRevision)))
            return Stop(NativeCraftingPlanStatus.Unresolved, "participant-revision-mismatch");
        if (context.Inputs is { } inputs && (inputs.Count > 512 ||
            inputs.Any(i => !Id(i.InvocationId) || !Id(i.Key) || !Id(i.EvidenceId) ||
                !Enum.IsDefined(i.Origin) || !DataValid(i.Value) || !Id(i.OccurrenceId) ||
                (i.EventId is not null && !Id(i.EventId)) || !InputContextValid(i.Context)) ||
            inputs.Select(i => (i.InvocationId, i.Key, i.OccurrenceId)).Distinct().Count() != inputs.Count))
            return Stop(NativeCraftingPlanStatus.Unresolved, "input-evidence-invalid");
        if (context.QualificationChoices is { } choices && (choices.Count > 512 ||
            choices.Any(c => !Id(c.InvocationId) || !Id(c.RequirementId) || !Id(c.OptionId) || !Id(c.EvidenceId)) ||
            choices.Select(c => (c.InvocationId, c.RequirementId)).Distinct().Count() != choices.Count))
            return Stop(NativeCraftingPlanStatus.Unresolved, "qualification-choice-invalid");
        if (context.Contributions is { } assignments && (assignments.Count > 512 ||
            assignments.Any(a => !Id(a.InvocationId) || !Id(a.Key) || !Id(a.EvidenceId) ||
                !Id(a.Role) || !context.Participants.ContainsKey(a.CharacterId)) ||
            assignments.Select(a => (a.InvocationId, a.Key, a.Role, a.CharacterId)).Distinct().Count() != assignments.Count))
            return Stop(NativeCraftingPlanStatus.Unresolved, "contribution-evidence-invalid");
        var priorEventUses = context.PriorInputEventUses ?? [];
        if (priorEventUses.Count > 512 || priorEventUses.Any(u => !Id(u.EventId)) ||
            priorEventUses.Select(u => u.EventId).Distinct(StringComparer.Ordinal).Count() != priorEventUses.Count)
            return Stop(NativeCraftingPlanStatus.Unresolved, "prior-input-event-evidence-invalid");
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

        var savedStaged = previous?.StagedItemChanges ?? [];
        if (savedStaged.Count > 128 ||
            savedStaged.Select(s => s.Change.ChangeId).Distinct(StringComparer.Ordinal).Count() != savedStaged.Count ||
            savedStaged.Select(s => s.Change.HoldingId).Distinct(StringComparer.Ordinal).Count() != savedStaged.Count ||
            savedStaged.Any(s => !Id(s.InvocationId) || s.InvocationId == "root" ||
                !Id(s.ParentInvocationId) || s.ParentInvocationId == s.InvocationId ||
                !Id(s.ProcedureId) || (s.Definition is not null && !ReferenceValid(s.Definition)) ||
                !Id(s.Change.ChangeId) ||
                !previous!.CommittedConsequenceIds.Contains(s.Change.ChangeId) ||
                !previous.CommittedConsequenceIds.Contains(StagedItemId(s)) ||
                previous.CommittedConsequenceIds.Contains(ItemReleaseId(s.Change.ChangeId)) ||
                previous.CommittedConsequenceIds.Contains(ItemDiscardId(s.Change.ChangeId)) ||
                !Id(s.Change.HoldingId) || s.Change.ExpectedRevision < 0 || !ProductValid(s.Change.Result)))
            return Stop(NativeCraftingPlanStatus.Unresolved, "staged-item-context-invalid");

        var visited = new HashSet<string>(StringComparer.Ordinal);
        var active = new HashSet<string>(StringComparer.Ordinal);
        var evidence = new List<NativeCraftingInvocationEvidence>();
        var requirementOutcomes = new List<NativeCraftingRequirementOutcome>();
        var receipts = (previous?.RequirementReceipts ?? []).ToList();
        var consumedInputs = new List<NativeCraftingVerifiedInput>();
        var inputEventUses = new Dictionary<string, NativeCraftingInputEventUse>(StringComparer.Ordinal);
        var uses = new List<NativeCraftingResourceUse>();
        var poolChanges = new List<NativeCraftingPoolChange>();
        var itemChanges = new List<NativeCraftingItemChange>();
        var stagedItems = savedStaged.ToDictionary(s => s.Change.ChangeId, StringComparer.Ordinal);
        var publishedItems = new List<NativeCraftingStagedItemChange>();
        var discardedItems = new List<NativeCraftingStagedItemChange>();
        var publishedIntermediates = new List<NativeCraftingIntermediatePublication>();
        var intermediateTransformations = new List<NativeCraftingIntermediateTransformation>();
        // Track all intermediate identities visible during this resolution, including
        // those fully consumed before the root returns its output.
        var intermediateProductIds = new HashSet<string>((previous?.Intermediates ?? [])
            .Select(i => i.Product.ProductId), StringComparer.Ordinal);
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
            pending.AddRange(inputs.Select(i => i with { Key = invocationId + "/" + i.Key, InvocationId = invocationId }));
            var result = new NativeCraftingStep(NativeCraftingPlanStatus.NeedsInput, "input-required", [], [], inputs);
            failure ??= result;
            return result;
        }
        bool ClaimInternal(string id)
        {
            if (!Id(id) || consequenceIds.Contains(id)) return false;
            if (consequenceIds.Count >= 4096)
            {
                Fail("persistent-ledger-limit");
                return false;
            }
            return consequenceIds.Add(id);
        }
        bool Claim(string id) => Id(id) && !id.StartsWith("input-occurrence:", StringComparison.Ordinal) &&
            !id.StartsWith("input-event:", StringComparison.Ordinal) &&
            !id.StartsWith("input-exclusive:", StringComparison.Ordinal) &&
            !id.StartsWith("spell-event:", StringComparison.Ordinal) &&
            !id.StartsWith("intermediate:", StringComparison.Ordinal) &&
            !id.StartsWith("product:", StringComparison.Ordinal) &&
            !id.StartsWith("staged-item:", StringComparison.Ordinal) &&
            !id.StartsWith("item-release:", StringComparison.Ordinal) &&
            !id.StartsWith("item-discard:", StringComparison.Ordinal) &&
            !id.StartsWith("intermediate-product:", StringComparison.Ordinal) &&
            !id.StartsWith("intermediate-transform:", StringComparison.Ordinal) && ClaimInternal(id);
        bool IsInputCommitted(string invocationId, string key, string occurrence) =>
            previous?.CommittedConsequenceIds.Contains(InputOccurrenceId(invocationId, key, occurrence)) == true;
        NativeCraftingVerifiedInput? ReadInput(NativeCraftingVerifiedInput? input,
            NativeCraftingProcedureDescriptor descriptor, NativeCraftingInputBinding? binding)
        {
            if (failure is not null || input is null) return null;
            if (binding is not null && !BindingMatches(input, binding))
            {
                Fail("input-occurrence-binding-mismatch");
                return null;
            }
            var alreadyRead = consumedInputs.Any(i => i.InvocationId == input.InvocationId &&
                i.Key == input.Key && i.OccurrenceId == input.OccurrenceId);
            if (alreadyRead) return input;
            var occurrenceId = InputOccurrenceId(input.InvocationId, input.Key, input.OccurrenceId);
            var eventId = input.EventId ?? input.EvidenceId;
            var eventKey = LedgerId("input-event:", eventId);
            var exclusiveKey = LedgerId("input-exclusive:", eventId);
            var reusable = descriptor.ReusableEvidenceInputKeys?.Contains(input.Key) == true;
            if (priorEventUses.Any(u => u.EventId == eventId && (u.Exclusive || !reusable)) ||
                !ClaimInternal(occurrenceId) || consequenceIds.Contains(exclusiveKey) ||
                (!reusable && consequenceIds.Contains(eventKey)) ||
                (!consequenceIds.Contains(eventKey) && !ClaimInternal(eventKey)) ||
                (!reusable && !ClaimInternal(exclusiveKey)))
            {
                Fail("input-occurrence-or-event-replayed");
                return null;
            }
            consumedInputs.Add(input);
            inputEventUses[eventId] = new(eventId, !reusable);
            return input;
        }

        long? RemainingHolding(string id)
        {
            if (!context.Holdings.TryGetValue(id, out var holding) || holding.HoldingId != id ||
                holding.AvailableQuantity < 0 || !ReferenceValid(holding.Definition)) return null;
            if (itemChanges.Any(i => i.HoldingId == id) || stagedItems.Values.Any(s => s.Change.HoldingId == id)) return 0;
            var remaining = holding.AvailableQuantity;
            foreach (var use in uses.Where(u => u.HoldingId == id)) remaining -= use.ConsumedQuantity;
            return remaining;
        }
        NativeResource? RemainingPool(string characterId, string resourceId)
        {
            var pool = pools.SingleOrDefault(p => p.CharacterId == characterId && p.Resource.Id == resourceId);
            if (pool is null) return null;
            var prior = poolChanges.LastOrDefault(p => p.Spend.CharacterId == characterId && p.Spend.ResourceId == resourceId);
            return pool.Resource with { Current = prior?.Change.Current ?? pool.Resource.Current };
        }
        bool RejectExpenditure(string reason) { Fail(reason); return false; }
        bool RecordExpenditures(IReadOnlyList<NativeCraftingResourceUse> resources,
            IReadOnlyList<NativeCraftingPoolSpend> spends, IReadOnlyList<NativeCraftingIntermediateUse> intermediateSpends)
        {
            if (failure is not null) return false;
            if (resources.Count > 128 || spends.Count > 128 || intermediateSpends.Count > 128)
                return RejectExpenditure("expenditure-limit");
            foreach (var use in resources)
            {
                if (!Claim(use.UseId) || use.ConsumedQuantity <= 0 ||
                    use.RetainedQuantity < 0 || use.RetainedQuantity > use.ConsumedQuantity ||
                    !context.Holdings.TryGetValue(use.HoldingId, out var holding) ||
                    holding.HoldingId != use.HoldingId || !ReferenceValid(holding.Definition) ||
                    holding.AvailableQuantity < use.ConsumedQuantity ||
                    (itemChanges.Any(i => i.HoldingId == use.HoldingId) ||
                        stagedItems.Values.Any(s => s.Change.HoldingId == use.HoldingId)))
                    return RejectExpenditure("invalid-or-duplicate-resource-use");
                var remaining = holding.AvailableQuantity;
                foreach (var prior in uses.Where(u => u.HoldingId == use.HoldingId)) remaining -= prior.ConsumedQuantity;
                if (use.ConsumedQuantity > remaining) return RejectExpenditure("insufficient-composed-resources");
                uses.Add(use);
            }
            foreach (var spend in spends)
            {
                var pool = pools.SingleOrDefault(p => p.CharacterId == spend.CharacterId && p.Resource.Id == spend.ResourceId);
                if (!Claim(spend.UseId) || pool?.Resource.Current is not int current)
                    return RejectExpenditure("resource-pool-unavailable");
                var prior = poolChanges.LastOrDefault(p => p.Spend.CharacterId == spend.CharacterId &&
                    p.Spend.ResourceId == spend.ResourceId);
                NativeCraftingSpellExpenditure? spell = null;
                if (spend.SpellEventId is not null || pool.Resource.SpellLevel is not null)
                {
                    spell = spells.SingleOrDefault(s => s.EventId == spend.SpellEventId &&
                        s.CharacterId == spend.CharacterId && s.ResourceId == spend.ResourceId && s.Amount == spend.Amount);
                    if (spell is null || !ClaimInternal("spell-event:" + spell.EventId))
                        return RejectExpenditure("spell-expenditure-unverified-or-replayed");
                }
                var change = NativeResourceResolution.Spend(pool.Resource, prior?.Change.Current ?? current, spend.Amount);
                if (change.Status != "resolved") return RejectExpenditure("resource-expenditure-unresolved");
                poolChanges.Add(new(spend, change, pool.EvidenceId, spell));
            }

            foreach (var use in intermediateSpends)
            {
                var key = (use.InvocationId, use.ProductId);
                if (!Claim(use.UseId) || use.Quantity <= 0 || !intermediate.TryGetValue(key, out var product) ||
                    product.Product.Quantity < use.Quantity) return RejectExpenditure("intermediate-use-unresolved-or-duplicate");
                // Generic intermediate accounting has no partition contract
                // for unique quirk occurrences or applicable magical allowances.
                // A quantity-only split would leave the same state available
                // for later transfer. Plain batch stock remains divisible.
                if (use.Quantity < product.Product.Quantity &&
                    (product.Product.Quirks.Count != 0 ||
                     (product.Product.ApplicableAllowanceReceiptIds ?? []).Count != 0))
                    return RejectExpenditure("intermediate-unique-state-split-unresolved");
                var marker = LedgerId("intermediate-product:", use.ProductId);
                if (!consequenceIds.Contains(marker) && !ClaimInternal(marker))
                    return RejectExpenditure("intermediate-product-identity-unresolved");
                if (product.Product.Quantity == use.Quantity) intermediate.Remove(key);
                else intermediate[key] = product with { Product = product.Product with { Quantity = product.Product.Quantity - use.Quantity } };
                intermediateUses.Add(use);
            }
            return true;
        }

        // Use the same verified invocation-role projection for read-only child
        // qualification preflight and actual invocation; neither creates authority.
        List<NativeCraftingRoleAssignment>? ResolveEffectiveRoles(string invocationId,
            NativeCraftingProcedureDescriptor descriptor, NativeCraftingProcedureDescriptor? parent,
            IReadOnlyList<NativeCraftingRoleAssignment>? parentRoles, out string? issue)
        {
            issue = null;
            var invocationScopes = roleScopes.Where(s => s.InvocationId == invocationId).ToArray();
            if (invocationScopes.Any(s => !descriptor.ParticipantRoles.Contains(s.Role) ||
                (s.Kind == NativeCraftingRoleScopeKind.Parent && (parentRoles is null ||
                    !parent!.ParticipantRoles.Contains(s.Role) ||
                    descriptor.InheritableParticipantRoles?.Contains(s.Role) != true))))
                { issue = "invocation-role-scope-not-permitted"; return null; }
            var effectiveRoles = new List<NativeCraftingRoleAssignment>();
            foreach (var role in descriptor.ParticipantRoles.Order(StringComparer.Ordinal))
            {
                var binding = invocationScopes.SingleOrDefault(s => s.Role == role);
                if (binding?.Kind == NativeCraftingRoleScopeKind.Explicit)
                    effectiveRoles.AddRange(binding.CharacterIds.Select(id => new NativeCraftingRoleAssignment(role, id)));
                else if (binding?.Kind == NativeCraftingRoleScopeKind.Parent)
                    effectiveRoles.AddRange(parentRoles!.Where(p => p.Role == role));
                else
                    effectiveRoles.AddRange(context.Roles.Where(p => p.Role == role));
            }
            if (descriptor.RequiredParticipantRoles?.Any(role => !effectiveRoles.Any(p => p.Role == role)) == true)
                { issue = "required-participant-unavailable"; return null; }
            return effectiveRoles;
        }

        NativeCraftingStep Invoke(NativeCraftingInvocation invocation, NativeCraftingProcedureDescriptor? parent,
            IReadOnlyList<NativeCraftingRoleAssignment>? parentRoles = null, string? parentInvocationId = null)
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
                var effectiveRoles = ResolveEffectiveRoles(invocation.Id, descriptor, parent, parentRoles, out var roleIssue);
                if (effectiveRoles is null) return Fail(roleIssue!);
                // Preserve the exact verified scopes in invocation provenance.
                var invocationScopes = roleScopes.Where(s => s.InvocationId == invocation.Id).ToArray();
                var requirements = (descriptor.MandatoryRequirements ?? []).Concat(recipe?.Requirements ?? []).ToArray();
                var parameters = recipe?.Parameters;
                var configuration = parent is null ? context.Configuration : invocation.Parameters;
                if (requirements.Length > 128 ||
                    requirements.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != requirements.Length ||
                    !ParametersValid(parameters, descriptor) || !ParametersValid(configuration, descriptor))
                    return Fail("unsupported-definition-mechanics");
                var invocationContributions = (context.Contributions ?? []).Where(c => c.InvocationId == invocation.Id).ToArray();
                if (invocationContributions.Any(c => !effectiveRoles.Contains(new(c.Role, c.CharacterId)) ||
                    descriptor.ContributionKeys?.Contains(c.Key) != true))
                    return Fail("unsupported-contribution");
                var invocationInputs = (context.Inputs ?? []).Where(i => i.InvocationId == invocation.Id &&
                    descriptor.InputKeys.Contains(i.Key)).ToArray();
                if (invocationInputs.Any(i =>
                    (i.Context?.RequirementId is { } requirementId && !requirements.Any(r =>
                        r.Id == requirementId && r.PhaseKey == i.Context.PhaseKey)) ||
                    (i.ParticipantRole is null) != (i.CharacterId is null) ||
                    (i.CharacterId is not null && !effectiveRoles.Contains(new(i.ParticipantRole!, i.CharacterId))) ||
                    (i.ContributionKey is not null && !invocationContributions.Any(c => c.Key == i.ContributionKey &&
                        c.Role == i.ParticipantRole && c.CharacterId == i.CharacterId))))
                    return Fail("input-participant-mismatch");
                var substitutions = invocation.Substitutions ?? new Dictionary<string, string>(StringComparer.Ordinal);
                if (substitutions.Keys.Any(k => !requirements.Any(r => r.Id == k)) ||
                    (parent is null && substitutions.Count != 0))
                    return Fail("invalid-substitution");
                var scope = new NativeCraftingScope(_catalog, context, request.OperationId, recipe, invocation, descriptor, configuration,
                    child => Invoke(child, descriptor, effectiveRoles, invocation.Id),
                    (childProcedure, childReference) => descriptor.ChildProcedures.Contains(childProcedure) &&
                        _authority.GetRecipe(context, childReference) is { } childRecipe &&
                        childRecipe.Reference == childReference && childRecipe.ProcedureId == childProcedure
                            ? childRecipe : null,
                    (childProcedure, childInvocation, role) =>
                    {
                        if (!descriptor.ChildProcedures.Contains(childProcedure) || !Id(childInvocation) ||
                            !_procedures.TryGetValue(childProcedure, out var child) ||
                            !child.Descriptor.ParticipantRoles.Contains(role)) return null;
                        return ResolveEffectiveRoles(childInvocation, child.Descriptor, descriptor, effectiveRoles, out _)?.Where(r => r.Role == role)
                            .Select(r => context.Participants[r.CharacterId]).ToArray();
                    },
                    () => intermediate.Values.ToArray(), () => stagedItems.Values.ToArray(), effectiveRoles, requirements,
                    RemainingHolding, RemainingPool, RecordExpenditures,
                    (key, occurrence, binding) => ReadInput(invocationInputs.SingleOrDefault(i =>
                        i.Key == key && i.OccurrenceId == occurrence), descriptor, binding),
                    (key, occurrence, binding) =>
                    {
                        var input = invocationInputs.SingleOrDefault(i => i.Key == key && i.OccurrenceId == occurrence);
                        if (input is null || IsInputCommitted(invocation.Id, key, occurrence)) return null;
                        if (binding is not null && !BindingMatches(input, binding))
                        {
                            Fail("input-occurrence-binding-mismatch");
                            return null;
                        }
                        return input;
                    },
                    reason => { Fail(reason); },
                    (key, occurrence) => IsInputCommitted(invocation.Id, key, occurrence),
                    receipts.Where(r => r.Outcome.InvocationId == invocation.Id &&
                        r.ProcedureId == descriptor.Id && r.Definition == recipe?.Reference &&
                        r.ParentInvocationId == parentInvocationId).ToArray());
                var execution = procedure.DetermineExecution(scope);
                if (failure is not null) return failure;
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
                var selectedRequirements = new Dictionary<string, (NativeCraftingRequirement Requirement, NativeCraftingRequirementOption Option)>(StringComparer.Ordinal);
                var choiceProofs = new Dictionary<string, string>(StringComparer.Ordinal);
                var invocationReceipts = receipts.Where(r => r.Outcome.InvocationId == invocation.Id).ToArray();
                if (invocationReceipts.Any(r => r.ProcedureId != descriptor.Id ||
                    r.Definition != recipe?.Reference || r.ParentInvocationId != parentInvocationId ||
                    !requirements.Any(req => req.Id == r.Outcome.RequirementId &&
                        req.Phase == r.Outcome.Phase && req.PhaseKey == r.Outcome.PhaseKey)))
                    return Fail("requirement-occurrence-source-mismatch");
                foreach (var requirement in requirements)
                {
                    var selected = requirement.Default;
                    if (!Id(requirement.Id) || requirement.Id.Contains('/') || !Enum.IsDefined(requirement.Phase) ||
                        (requirement.Phase == NativeCraftingRequirementPhase.Initiation && requirement.PhaseKey is not null) ||
                        (requirement.Phase == NativeCraftingRequirementPhase.Stage && requirement.PhaseKey is null) ||
                        (requirement.CompletionBoundary is { } declaredBoundary &&
                            (requirement.Phase != NativeCraftingRequirementPhase.Completion ||
                                !CompletionAllowed(declaredBoundary, execution.Value, parent is null, descriptor))) ||
                        (requirement.PhaseKey is not null && !Id(requirement.PhaseKey)) ||
                        !OptionValid(selected, descriptor, requirement.Phase) ||
                        (requirement.Alternatives is { } alternatives && (alternatives.Count > 32 ||
                            alternatives.Any(a => !Id(a.Key) || a.Key == "default" || !OptionValid(a.Value, descriptor, requirement.Phase)))) ||
                        (requirement.ContextualSubstitutions is { } replacements && (replacements.Count > 32 ||
                            replacements.Any(a => !Id(a.Key) || !Id(a.Value.ParentProcedureId) ||
                                !OptionValid(a.Value.Replacement, descriptor, requirement.Phase)))))
                        return Fail("unsupported-requirement");
                    var choice = invocationChoices.SingleOrDefault(c => c.RequirementId == requirement.Id);
                    var savedGate = requirement.Phase == NativeCraftingRequirementPhase.Initiation
                        ? invocationReceipts.SingleOrDefault(r => r.Outcome.RequirementId == requirement.Id &&
                            r.Outcome.Phase == NativeCraftingRequirementPhase.Initiation && r.Outcome.OccurrenceId == "gate")
                        : null;
                    if (savedGate is not null)
                    {
                        if (savedGate.SubstitutionId != substitutions.GetValueOrDefault(requirement.Id) ||
                            (choice is not null && choice.OptionId != savedGate.ChoiceId))
                            return Fail("initiation-choice-or-substitution-mismatch");
                        if (choice is null && savedGate.ChoiceId is not null)
                            choice = new(invocation.Id, requirement.Id, savedGate.ChoiceId, savedGate.ChoiceEvidenceId!);
                    }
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
                        choiceProofs.Add(requirement.Id, choice.EvidenceId);
                    }
                    else if (choice is not null) return Fail("unexpected-qualification-choice");

                    selectedRequirements.Add(requirement.Id, (requirement, selected));
                }

                // The same outstanding-occurrence validation is used for
                // procedure requests and requirement-originated requests.
                bool RequestsValid(IReadOnlyList<NativeCraftingInput> inputs) =>
                    inputs.Count is > 0 and <= 512 &&
                    inputs.All(i => descriptor.InputKeys.Contains(i.Key) && Id(i.Kind) &&
                        Id(i.OccurrenceId) && i.InvocationId is null &&
                        !IsInputCommitted(invocation.Id, i.Key, i.OccurrenceId) &&
                        !invocationInputs.Any(v => v.Key == i.Key && v.OccurrenceId == i.OccurrenceId) &&
                        (i.Binding is not { } binding || (InputContextValid(binding.Context) &&
                            (binding.Context?.RequirementId is not { } id || requirements.Any(r =>
                                r.Id == id && r.PhaseKey == binding.Context.PhaseKey)) &&
                            (binding.ParticipantRole is null) == (binding.CharacterId is null) &&
                            (binding.CharacterId is null || effectiveRoles.Contains(new(binding.ParticipantRole!, binding.CharacterId))) &&
                            (binding.ContributionKey is null || invocationContributions.Any(c =>
                                c.Key == binding.ContributionKey && c.Role == binding.ParticipantRole && c.CharacterId == binding.CharacterId))))) &&
                    inputs.Select(i => (i.Key, i.OccurrenceId)).Distinct().Count() == inputs.Count;

                var applicable = new HashSet<(string Id, NativeCraftingRequirementPhase Phase, string Occurrence, string? Key)>();
                var completionCheckpoints = new Dictionary<(string Id, NativeCraftingRequirementPhase Phase, string Occurrence, string? Key), NativeCraftingCompletionKind>();
                NativeCraftingRequirementOutcome Evaluate(string id, NativeCraftingRequirementPhase phase,
                    string occurrence, string? phaseKey)
                {
                    if (requirementOutcomes.Count >= 4096)
                    {
                        Fail("requirement-outcome-limit");
                        return new(invocation.Id, id, phase, occurrence, phaseKey, new("", "", ""), [], null, null);
                    }
                    if (failure is not null || !Id(occurrence) ||
                        !selectedRequirements.TryGetValue(id, out var entry) ||
                        entry.Requirement.Phase != phase || entry.Requirement.PhaseKey != phaseKey ||
                        (phase != NativeCraftingRequirementPhase.Initiation && !applicable.Contains((id, phase, occurrence, phaseKey))) ||
                        requirementOutcomes.Any(o => o.InvocationId == invocation.Id && o.RequirementId == id &&
                            o.OccurrenceId == occurrence))
                    {
                        Fail("requirement-evaluation-not-permitted");
                        return new(invocation.Id, id, phase, occurrence, phaseKey,
                            new("", "", ""), [], null, null);
                    }
                    var selected = entry.Option;
                    NativeCraftingCompletionKind? checkpointBoundary = completionCheckpoints.TryGetValue(
                        (id, phase, occurrence, phaseKey), out var plannedBoundary) ? plannedBoundary : null;
                    var prior = receipts.SingleOrDefault(r => r.Outcome.InvocationId == invocation.Id &&
                        r.Outcome.RequirementId == id && r.Outcome.OccurrenceId == occurrence &&
                        r.Outcome.Phase == phase && r.Outcome.PhaseKey == phaseKey);
                    if (prior is not null)
                    {
                        if (prior.ProcedureId != descriptor.Id || prior.Definition != recipe?.Reference ||
                            prior.ParentInvocationId != parentInvocationId || prior.Outcome.Option != selected ||
                            prior.ChoiceId != selectedChoices.GetValueOrDefault(id) ||
                            prior.SubstitutionId != substitutions.GetValueOrDefault(id) ||
                            prior.Outcome.CompletionBoundary != checkpointBoundary ||
                            (phase == NativeCraftingRequirementPhase.Execution && phaseKey is null) ||
                            phase == NativeCraftingRequirementPhase.Completion)
                        {
                            Fail("requirement-occurrence-source-mismatch");
                            return prior.Outcome with { Satisfied = null };
                        }
                        var saved = prior.Outcome with { PreviouslyCommitted = true };
                        requirementOutcomes.Add(saved);
                        return saved;
                    }
                    if (phase == NativeCraftingRequirementPhase.Initiation && previous is not null &&
                        (parent is null || invocationReceipts.Length != 0))
                    {
                        Fail("initiation-receipt-missing");
                        return new(invocation.Id, id, phase, occurrence, phaseKey, selected, [], null, null);
                    }
                    var participants = scope.ParticipantsForRole(selected.ParticipantRole);
                    if (selected.ContributionKey is not null)
                        participants = participants.Where(p => invocationContributions.Any(c =>
                            c.Key == selected.ContributionKey && c.Role == selected.ParticipantRole &&
                            c.CharacterId == p.CharacterId)).ToArray();
                    var applicableContributions = invocationContributions.Where(c =>
                        c.Role == selected.ParticipantRole && participants.Any(p => p.CharacterId == c.CharacterId) &&
                        (selected.ContributionKey is null || c.Key == selected.ContributionKey)).ToArray();
                    var occurrenceInputs = invocationInputs.Where(i => i.Context?.RequirementId == id &&
                        i.Context.RequirementOccurrenceId == occurrence && i.Context.PhaseKey == phaseKey).ToArray();
                    if (occurrenceInputs.Any(i =>
                        (selected.ContributionKey is not null && (i.CharacterId is null ||
                            i.ContributionKey != selected.ContributionKey)) ||
                        (i.CharacterId is not null &&
                            (i.ParticipantRole != selected.ParticipantRole || !participants.Any(p => p.CharacterId == i.CharacterId)))))
                    {
                        Fail("requirement-input-participant-mismatch");
                        return new(invocation.Id, id, phase, occurrence, phaseKey, selected,
                            participants.Select(p => p.CharacterId).ToArray(), null, null);
                    }
                    var verified = occurrenceInputs.Select(i => ReadInput(i, descriptor, null)).ToArray();
                    var occurrenceContext = new NativeCraftingRequirementOccurrenceContext(invocation.Id, id, phase,
                        occurrence, phaseKey, applicableContributions, verified.OfType<NativeCraftingVerifiedInput>().ToArray(), checkpointBoundary);
                    NativeCraftingRequirementDecision decision;
                    if (failure is not null)
                        decision = new(null);
                    else if (participants.Count < selected.MinimumParticipants ||
                        (selected.MaximumParticipants is int max && participants.Count > max))
                        decision = new(false, context.AuthorityEvidenceId);
                    else if (selected.MechanicKey == "competency" &&
                        selected.Quantifier != NativeCraftingParticipantQuantifier.Collective)
                    {
                        if (participants.Any(p => p.Competencies.Values.Any(v => v.Ranks < 0)))
                            decision = new(null);
                        else
                        {
                            var results = participants.Select(p => NativeCompetencyTraining.CheckPrerequisite(_catalog,
                                p.Competencies, new(selected.SubjectId, selected.MinimumRanks,
                                    selected.RequiresProficiency)).Satisfied).ToArray();
                            bool? satisfied = selected.Quantifier == NativeCraftingParticipantQuantifier.All
                                ? results.Contains(false) ? false : results.Contains(null) ? null : true
                                : results.Contains(true) ? true : results.Contains(null) ? null : false;
                            decision = new(satisfied, context.AuthorityEvidenceId);
                        }
                    }
                    else decision = scope.EvaluateEvidence(() =>
                        procedure.EvaluateRequirement(scope, selected, participants, occurrenceContext));
                    var requested = decision.RequiredInputs;
                    if (requested is { Count: > 0 })
                    {
                        // Interactive evidence is missing, not a confirmed failure.
                        // Binding must identify this precise requirement occurrence
                        // and any performer must belong to its evaluated cohort.
                        if (decision.Satisfied is not null || decision.EvidenceId is not null ||
                            !RequestsValid(requested) ||
                            requested.Any(i => i.Binding is not { Context: { } bindingContext } binding ||
                                bindingContext.RequirementId != id ||
                                bindingContext.RequirementOccurrenceId != occurrence ||
                                bindingContext.PhaseKey != phaseKey ||
                                (binding.CharacterId is not null &&
                                    (binding.ParticipantRole != selected.ParticipantRole ||
                                        !participants.Any(p => p.CharacterId == binding.CharacterId))) ||
                                (selected.ContributionKey is not null && (binding.CharacterId is null ||
                                    binding.ContributionKey != selected.ContributionKey))))
                            Fail("invalid-requirement-interaction");
                        else if (failure is null)
                            Need(invocation.Id, requested);
                    }
                    var outcome = new NativeCraftingRequirementOutcome(invocation.Id, id, phase, occurrence, phaseKey,
                        selected, participants.Select(p => p.CharacterId).ToArray(),
                        Id(decision.EvidenceId) ? decision.Satisfied : null, decision.EvidenceId, occurrenceContext.Inputs,
                        CompletionBoundary: checkpointBoundary,
                        RequiredInputs: requested is { Count: > 0 } && failure?.Status == NativeCraftingPlanStatus.NeedsInput
                            ? requested : null);
                    requirementOutcomes.Add(outcome);
                    if (outcome.Satisfied is not null &&
                        (phase != NativeCraftingRequirementPhase.Initiation || outcome.Satisfied == true))
                    {
                        if (receipts.Count >= 4096) Fail("requirement-receipt-limit");
                        else receipts.Add(new(descriptor.Id, recipe?.Reference, outcome, parentInvocationId,
                            selectedChoices.GetValueOrDefault(id), choiceProofs.GetValueOrDefault(id),
                            substitutions.GetValueOrDefault(id)));
                    }
                    return outcome;
                }

                foreach (var entry in selectedRequirements.Values.Where(r =>
                    r.Requirement.Phase == NativeCraftingRequirementPhase.Initiation))
                {
                    var outcome = Evaluate(entry.Requirement.Id, NativeCraftingRequirementPhase.Initiation, "gate", null);
                    if (failure is not null) return failure;
                    if (outcome.Satisfied is null) return Fail("requirement-unresolved");
                    if (outcome.Satisfied == false) return Fail("requirement-not-satisfied", NativeCraftingPlanStatus.Ineligible);
                    requirementEvidence.Add(entry.Requirement.Id, outcome.EvidenceId!);
                }
                if (choiceInputs.Count != 0) return Need(invocation.Id, choiceInputs);
                scope.SetInitiationOutcomes(requirementOutcomes.Where(o => o.InvocationId == invocation.Id &&
                    o.Phase == NativeCraftingRequirementPhase.Initiation).ToArray());
                var timed = selectedRequirements.Values.Where(r =>
                    r.Requirement.Phase != NativeCraftingRequirementPhase.Initiation).ToArray();
                if (timed.Length != 0)
                {
                    var checkpoints = procedure.PlanRequirements(scope);
                    if (failure is not null) return failure;
                    if (checkpoints is null || checkpoints.Count > 512 ||
                        checkpoints.Distinct().Count() != checkpoints.Count ||
                        checkpoints.Any(c => !Id(c.OccurrenceId) || c.Phase == NativeCraftingRequirementPhase.Initiation ||
                            (c.Phase == NativeCraftingRequirementPhase.Completion) != (c.CompletionBoundary is not null) ||
                            (c.CompletionBoundary is { } b && !CompletionAllowed(b, execution.Value, parent is null, descriptor)) ||
                            !timed.Any(r => MatchesCheckpoint(r.Requirement, c))))
                        return Fail("requirement-applicability-unresolved");
                    foreach (var checkpoint in checkpoints)
                        foreach (var entry in timed.Where(r => MatchesCheckpoint(r.Requirement, checkpoint)))
                        {
                            var key = (entry.Requirement.Id, checkpoint.Phase, checkpoint.OccurrenceId, checkpoint.PhaseKey);
                            if (!applicable.Add(key)) return Fail("duplicate-applicable-requirement");
                            if (checkpoint.CompletionBoundary is { } completionKind)
                                completionCheckpoints.Add(key, completionKind);
                        }
                    if (applicable.Count > 4096 || timed.Any(r => r.Requirement.Phase == NativeCraftingRequirementPhase.Execution &&
                        r.Requirement.PhaseKey is null && !applicable.Any(a => a.Id == r.Requirement.Id)))
                        return Fail("execution-requirement-not-applicable");
                    if (execution == NativeCraftingExecutionKind.Persistent && parent is null &&
                        timed.Any(r => r.Requirement.Phase == NativeCraftingRequirementPhase.Completion &&
                            r.Requirement.CompletionBoundary is null or NativeCraftingCompletionKind.Activity) &&
                        (descriptor.CompletionLifecycleStates is not { Count: > 0 } ||
                            descriptor.CompletionLifecycleStates.Any(state => !descriptor.Transitions.Any(t => t.To == state))))
                        return Fail("completion-lifecycle-undefined");
                }
                scope.SetRequirementEvaluator((id, phase, occurrence, key) =>
                    phase == NativeCraftingRequirementPhase.Initiation
                        ? RejectGateEvaluation(id, phase, occurrence, key)
                        : Evaluate(id, phase, occurrence, key));
                NativeCraftingRequirementOutcome RejectGateEvaluation(string id, NativeCraftingRequirementPhase phase,
                    string occurrence, string? key)
                {
                    Fail("gate-evaluation-not-permitted");
                    return new(invocation.Id, id, phase, occurrence, key, new("", "", ""), [], null, null);
                }
                var evidenceIndex = evidence.Count;
                evidence.Add(new(invocation.Id, recipe?.Reference, descriptor.Id, execution.Value,
                    substitutions.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
                    requirementEvidence, selectedChoices,
                    invocationContributions, invocationInputs, effectiveRoles.ToArray(), invocationScopes));
                scope.EnableComposition();
                NativeCraftingStep step;
                try { step = procedure.Resolve(scope); }
                finally { scope.DisableComposition(); }
                if (failure is not null) return failure;
                if (step.Status == NativeCraftingPlanStatus.NeedsInput)
                {
                    if (step.Resources.Count != 0 || step.Products.Count != 0 || step.ActivityUpdate is not null ||
                        step.ComposedProgress is not null || step.PoolSpends?.Count > 0 || step.ItemChanges?.Count > 0 ||
                        step.IntermediateUses?.Count > 0 || step.ReleaseItemChangeIds?.Count > 0 ||
                        step.DiscardItemChangeIds?.Count > 0 || step.IntermediateTransfers?.Count > 0 ||
                        step.IntermediateChanges?.Count > 0 ||
                        step.Completion is not null || !RequestsValid(step.RequiredInputs))
                        return Fail("invalid-interaction");
                    return Need(invocation.Id, step.RequiredInputs);
                }
                if (step.Status != NativeCraftingPlanStatus.Resolved)
                    return Fail(step.Outcome, step.Status == NativeCraftingPlanStatus.Ineligible
                        ? NativeCraftingPlanStatus.Ineligible : NativeCraftingPlanStatus.Unresolved);
                if (requirementOutcomes.Any(o => o.InvocationId == invocation.Id && o.Satisfied is null))
                    return Fail("execution-requirement-unresolved");
                if (applicable.Any(a => !requirementOutcomes.Any(o => o.InvocationId == invocation.Id &&
                    o.RequirementId == a.Id && o.Phase == a.Phase && o.OccurrenceId == a.Occurrence && o.PhaseKey == a.Key)))
                    return Fail("applicable-requirement-not-evaluated");
                var releases = step.ReleaseItemChangeIds ?? [];
                if (releases.Count > 128 || (parent is not null && releases.Count != 0) ||
                    releases.Any(id => !Id(id) || !stagedItems.ContainsKey(id)) ||
                    releases.Distinct(StringComparer.Ordinal).Count() != releases.Count)
                    return Fail("invalid-composed-item-release");
                var discards = step.DiscardItemChangeIds ?? [];
                if (discards.Count > 128 || (parent is not null && discards.Count != 0) ||
                    discards.Any(id => !Id(id) || !stagedItems.ContainsKey(id) || releases.Contains(id)) ||
                    discards.Distinct(StringComparer.Ordinal).Count() != discards.Count)
                    return Fail("invalid-composed-item-discard");
                var transfers = step.IntermediateTransfers ?? [];
                if (transfers.Count > 128 || (parent is not null && transfers.Count != 0) ||
                    transfers.Any(t => !Id(t.UseId) || !Id(t.InvocationId) || !Id(t.ProductId) ||
                        !Id(t.OutputProductId) || t.Quantity <= 0) ||
                    transfers.Select(t => t.OutputProductId).Distinct(StringComparer.Ordinal).Count() != transfers.Count ||
                    transfers.Any(t => step.Products.Any(p => p.ProductId == t.OutputProductId)))
                    return Fail("invalid-intermediate-transfer");
                var materialResult = step.Products.Any(p => p.Kind != NativeCraftingProductKind.Intermediate) ||
                    step.ItemChanges?.Count > 0 || releases.Count > 0 || transfers.Count > 0 || step.IntermediateChanges?.Count > 0;
                var terminalLifecycle = step.ActivityUpdate is { } completion &&
                    descriptor.CompletionLifecycleStates?.Contains(completion.Lifecycle) == true;
                // Legacy immediate outputs are invocation completion. Persistent
                // outputs and persistent child progress require explicit semantics.
                var boundary = step.Completion ?? (execution == NativeCraftingExecutionKind.Immediate && materialResult
                    ? NativeCraftingCompletionKind.Invocation : NativeCraftingCompletionKind.Operation);
                if (!CompletionAllowed(boundary, execution.Value, parent is null, descriptor) ||
                    (execution == NativeCraftingExecutionKind.Persistent && (materialResult || parent is not null || terminalLifecycle) &&
                        step.Completion is null) ||
                    (execution == NativeCraftingExecutionKind.Immediate && timed.Any(r =>
                        r.Requirement.Phase == NativeCraftingRequirementPhase.Completion) && step.Completion is null) ||
                    (boundary == NativeCraftingCompletionKind.Activity) != terminalLifecycle ||
                    (materialResult && boundary is NativeCraftingCompletionKind.Operation or NativeCraftingCompletionKind.Stage))
                    return Fail("completion-declaration-invalid");
                if (timed.Any(r => (CompletionDue(r.Requirement, boundary) ||
                    CompletionDue(r.Requirement, NativeCraftingCompletionKind.Operation)) &&
                    !completionCheckpoints.Any(a => a.Key.Id == r.Requirement.Id &&
                        a.Value == (r.Requirement.CompletionBoundary ?? boundary))))
                    return Fail("completion-requirement-not-applicable");
                evidence[evidenceIndex] = evidence[evidenceIndex] with { Completion = boundary };
                step = step with { Completion = boundary };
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
                // Discard first so a separately returned, independently authorized
                // resource use or item change can act on the original holding.
                // No refund, mutation, or destruction is implied by discard.
                foreach (var id in discards)
                {
                    var staged = stagedItems[id];
                    if (!ClaimInternal(ItemDiscardId(id)))
                        return Fail("composed-item-discard-replayed");
                    stagedItems.Remove(id);
                    discardedItems.Add(staged);
                }
                if (!RecordExpenditures(step.Resources, step.PoolSpends ?? [], step.IntermediateUses ?? []))
                    return failure!;
                var intermediateChanges = step.IntermediateChanges ?? [];
                // Only the reviewed Forging-to-Enchanting addition is supported.
                // No general intermediate mutation, replacement, or split contract.
                if (intermediateChanges.Count > 1 || (intermediateChanges.Count != 0 &&
                    (parent?.Id != "forging" || descriptor.Id != "enchanting" ||
                     boundary != NativeCraftingCompletionKind.Invocation || step.Products.Count != 0 ||
                     step.ItemChanges?.Count > 0)))
                    return Fail("intermediate-transformation-not-permitted");
                foreach (var change in intermediateChanges)
                {
                    var key = (change.Expected.InvocationId, change.Expected.Product.ProductId);
                    if (!intermediate.TryGetValue(key, out var source) ||
                        source.ProcedureId != "manufacturing" ||
                        !JsonElement.DeepEquals(JsonSerializer.SerializeToElement(source),
                            JsonSerializer.SerializeToElement(change.Expected)) ||
                        !IntermediateAdditionMatches(source.Product, change.Result, request.OperationId,
                            invocation.Id, recipe?.Reference) ||
                        !Claim(change.ChangeId) ||
                        !ClaimInternal(LedgerId("intermediate-transform:", key.Item1, key.Item2)))
                        return Fail("intermediate-transformation-unresolved-or-duplicate");
                    intermediate[key] = source with { Product = change.Result };
                    intermediateTransformations.Add(new(invocation.Id, recipe?.Reference, change));
                }
                foreach (var change in step.ItemChanges ?? [])
                {
                    var item = existingItems.SingleOrDefault(i => i.HoldingId == change.HoldingId);
                    if (!Claim(change.ChangeId) || !ItemChangeMatches(change, item) ||
                        uses.Any(u => u.HoldingId == change.HoldingId) || itemChanges.Any(i => i.HoldingId == change.HoldingId) ||
                        stagedItems.Values.Any(s => s.Change.HoldingId == change.HoldingId))
                        return Fail("item-change-unresolved-or-duplicate");
                    if (parent is null)
                        itemChanges.Add(change);
                    else
                    {
                        var staged = new NativeCraftingStagedItemChange(invocation.Id, descriptor.Id,
                            recipe?.Reference, parentInvocationId!, change);
                        if (stagedItems.Count >= 128 || !ClaimInternal(StagedItemId(staged)) ||
                            !stagedItems.TryAdd(change.ChangeId, staged))
                            return Fail("staged-item-limit-or-duplicate");
                    }
                }
                foreach (var id in releases)
                {
                    var staged = stagedItems[id];
                    if (!ItemChangeMatches(staged.Change, existingItems.SingleOrDefault(i => i.HoldingId == staged.Change.HoldingId)))
                        return Fail("staged-item-revision-mismatch");
                    if (!ClaimInternal(ItemReleaseId(id)))
                        return Fail("composed-item-release-replayed");
                    stagedItems.Remove(id);
                    itemChanges.Add(staged.Change);
                    publishedItems.Add(staged);
                }
                foreach (var product in step.Products.Where(p => p.Kind == NativeCraftingProductKind.Intermediate))
                {
                    // Stable occurrence identity cannot be regenerated in a later
                    // operation, even after the intermediate has been consumed.
                    var id = IntermediateOccurrenceId(invocation.Id, product.ProductId);
                    if (consequenceIds.Contains("product:" + product.ProductId) ||
                        !ClaimInternal(id) || intermediate.Count >= 128 ||
                        !intermediate.TryAdd((invocation.Id, product.ProductId),
                            new(invocation.Id, product, descriptor.Id, recipe?.Reference)))
                        return Fail("duplicate-intermediate");
                    // Record the product identity even when its stock is later
                    // exhausted; an ordinary award may not masquerade as a transfer.
                    var productMarker = LedgerId("intermediate-product:", product.ProductId);
                    if (!consequenceIds.Contains(productMarker) && !ClaimInternal(productMarker))
                        return Fail("intermediate-product-identity-unresolved");
                    intermediateProductIds.Add(product.ProductId);
                }
                foreach (var transfer in transfers)
                {
                    // Inventory occurrence IDs are separate from internal stock
                    // identities, even when the complete stack is transferred.
                    if (intermediateProductIds.Contains(transfer.OutputProductId) ||
                        consequenceIds.Contains(LedgerId("intermediate-product:", transfer.OutputProductId)))
                        return Fail("intermediate-transfer-output-id-conflict");
                    var key = (transfer.InvocationId, transfer.ProductId);
                    if (!intermediate.TryGetValue(key, out var source) || source.Product.Quantity < transfer.Quantity ||
                        !RecordExpenditures([], [], [new(transfer.UseId, transfer.InvocationId, transfer.ProductId, transfer.Quantity)]))
                        return Fail("intermediate-transfer-unresolved");
                    var award = source.Product with { ProductId = transfer.OutputProductId,
                        Quantity = transfer.Quantity, Kind = NativeCraftingProductKind.Final };
                    if (!ProductValid(award)) return Fail("intermediate-transfer-product-invalid");
                    publishedIntermediates.Add(new(transfer, source, award));
                }
                return step;
            }
            finally { active.Remove(descriptor.Id); }
        }

        var root = Invoke(new("root", request.Selection), null);
        var result = failure ?? root;
        if (result.Status == NativeCraftingPlanStatus.Resolved && intermediate.Count != 0 &&
            (rootExecution == NativeCraftingExecutionKind.Immediate || root.Completion == NativeCraftingCompletionKind.Activity))
            result = Fail("undisposed-intermediates");
        if (result.Status == NativeCraftingPlanStatus.Resolved && stagedItems.Values.Any(s =>
            !ItemChangeMatches(s.Change, existingItems.SingleOrDefault(i => i.HoldingId == s.Change.HoldingId))))
            result = Fail("staged-item-revision-mismatch");
        if (result.Status == NativeCraftingPlanStatus.Resolved && stagedItems.Count != 0 &&
            (rootExecution == NativeCraftingExecutionKind.Immediate || root.Completion == NativeCraftingCompletionKind.Activity))
            result = Fail("unreleased-composed-item-changes");
        var ordinaryProducts = root.Products.Where(p => p.Kind != NativeCraftingProductKind.Intermediate).ToArray();
        if (result.Status == NativeCraftingPlanStatus.Resolved && ordinaryProducts.Any(p =>
            intermediateProductIds.Contains(p.ProductId) || consequenceIds.Contains(LedgerId("intermediate-product:", p.ProductId))))
            result = Fail("intermediate-publication-requires-transfer");
        var awards = ordinaryProducts.Concat(publishedIntermediates.Select(p => p.Product)).ToArray();
        if (result.Status == NativeCraftingPlanStatus.Resolved && awards.Length > 128)
            result = Fail("product-award-limit");
        if (result.Status == NativeCraftingPlanStatus.Resolved &&
            awards.Any(p => !ClaimInternal("product:" + p.ProductId)))
            result = Fail("duplicate-product-occurrence");
        var resolved = result.Status == NativeCraftingPlanStatus.Resolved;
        NativeCraftingActivityState? nextActivity = null;
        if (resolved && root.ActivityUpdate is { } update)
            nextActivity = new(request.ActivityId!, previous is null ? 0 : previous.Revision + 1,
                evidence[0].ProcedureId, request.Selection.Definition, update.Lifecycle, update.SchemaVersion,
                update.Progress.Clone(), consequenceIds.Order(StringComparer.Ordinal).ToArray(),
                intermediate.Values.ToArray(),
                request.RulesetId, request.Fingerprint, request.CharacterId, receipts.ToArray(), stagedItems.Values.ToArray());
        return new(7, request, context.AuthorityEvidenceId, result.Status, result.Outcome,
            evidence.ToArray(), resolved ? uses.ToArray() : [],
            resolved ? awards : [],
            result.Status == NativeCraftingPlanStatus.NeedsInput ? pending.ToArray() : [],
            nextActivity, context.Participants.Values.OrderBy(p => p.CharacterId, StringComparer.Ordinal)
                .Select(p => new NativeCraftingParticipantRevision(p.CharacterId, p.StateRevision)).ToArray(),
            resolved ? poolChanges.ToArray() : [], resolved ? itemChanges.ToArray() : [],
            resolved ? intermediateUses.ToArray() : [],
            context.Participants.Values.OrderBy(p => p.CharacterId, StringComparer.Ordinal)
                .Select(p => new NativeCraftingParticipantEvidence(p.CharacterId, p.StateRevision, p.EvidenceId)).ToArray(),
            context.Roles.ToArray(), requirementOutcomes.ToArray(), resolved ? consumedInputs.ToArray() : [],
            resolved ? inputEventUses.Values.ToArray() : [], resolved ? publishedItems.ToArray() : [],
            resolved ? discardedItems.ToArray() : [], resolved ? publishedIntermediates.ToArray() : [],
            resolved ? intermediateTransformations.ToArray() : []);
    }

    private static string LedgerId(string prefix, params string[] parts) =>
        prefix + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(parts)));
    private static bool IntermediateAdditionMatches(NativeCraftingProduct before,
        NativeCraftingProduct after, Guid operationId, string invocationId, NativeCraftingReference? recipe)
    {
        if (before.Quantity != 1 || before.Kind != NativeCraftingProductKind.Intermediate ||
            after.ProductId != before.ProductId || after.Definition != before.Definition ||
            after.Quantity != before.Quantity || after.Kind != before.Kind ||
            after.RecoverySourceId != before.RecoverySourceId ||
            !ProductValid(after) || !NativeCraftingQuirks.ValidProduct(after)) return false;
        static bool Same<T>(T a, T b) => JsonElement.DeepEquals(
            JsonSerializer.SerializeToElement(a), JsonSerializer.SerializeToElement(b));
        if (before.Properties.Any(p => !after.Properties.Any(q => Same(p, q))) ||
            before.Quirks.Any(p => !after.Quirks.Any(q => Same(p, q))) ||
            (before.ProductionReceipts ?? []).Any(p => !(after.ProductionReceipts ?? []).Any(q => Same(p, q))) ||
            (before.ApplicableAllowanceReceiptIds ?? []).Any(id => !(after.ApplicableAllowanceReceiptIds ?? []).Contains(id)))
            return false;
        var receipts = (after.ProductionReceipts ?? []).Where(p =>
            !(before.ProductionReceipts ?? []).Any(q => q.ReceiptId == p.ReceiptId)).ToArray();
        var added = after.Quirks.Where(q => !before.Quirks.Any(p => p.OccurrenceId == q.OccurrenceId)).ToArray();
        return receipts is { Length: 1 } && receipts[0].OperationId == operationId &&
            receipts[0].InvocationId == invocationId && receipts[0].Recipe == recipe &&
            receipts[0].ProcedureId == "enchanting" && receipts[0].ProducingProductId == before.ProductId &&
            receipts[0].Potency is not null && receipts[0].OriginalAllowanceReceiptId is null &&
            (after.ApplicableAllowanceReceiptIds ?? []).ToHashSet(StringComparer.Ordinal)
                .SetEquals((before.ApplicableAllowanceReceiptIds ?? []).Append(receipts[0].ReceiptId)) &&
            !(before.ApplicableAllowanceReceiptIds ?? []).Contains(receipts[0].ReceiptId) &&
            added.All(q => q.OriginKind == "enchanting" && q.ProducerReceiptId == receipts[0].ReceiptId) &&
            receipts[0].GeneratedOccurrenceIds.ToHashSet(StringComparer.Ordinal)
                .SetEquals(added.Select(q => q.OccurrenceId));
    }
    private static bool ItemChangeMatches(NativeCraftingItemChange change, NativeCraftingExistingItem? item) =>
        item is not null && item.Revision == change.ExpectedRevision && ProductValid(change.Result) &&
        change.Result.ProductId == item.Product.ProductId && change.Result.Definition == item.Product.Definition &&
        change.Result.Quantity == item.Product.Quantity && change.Result.Kind == item.Product.Kind &&
        change.Result.RecoverySourceId == item.Product.RecoverySourceId;
    private static string StagedItemId(NativeCraftingStagedItemChange staged) =>
        LedgerId("staged-item:", staged.InvocationId, staged.ProcedureId, staged.ParentInvocationId,
            staged.Definition?.DefinitionId ?? "", staged.Definition?.SourceId ?? "", staged.Definition?.Revision ?? "",
            staged.Change.ChangeId, staged.Change.HoldingId, staged.Change.ExpectedRevision.ToString(System.Globalization.CultureInfo.InvariantCulture));
    private static string ItemReleaseId(string changeId) => LedgerId("item-release:", changeId);
    private static string ItemDiscardId(string changeId) => LedgerId("item-discard:", changeId);
    private static string InputOccurrenceId(string invocationId, string key, string occurrence) =>
        LedgerId("input-occurrence:", invocationId, key, occurrence);
    private static string IntermediateOccurrenceId(string invocationId, string productId) =>
        LedgerId("intermediate:", invocationId, productId);
    private static bool InputContextValid(NativeCraftingInputContext? c) =>
        c is null || ((c.RequirementId is null) == (c.RequirementOccurrenceId is null) &&
            (c.RequirementId is null || (Id(c.RequirementId) && Id(c.RequirementOccurrenceId))) &&
            (c.PhaseKey is null || Id(c.PhaseKey)) &&
            (c.MechanicalContext is null || ProgressValid(c.MechanicalContext.Value)));
    private static bool BindingMatches(NativeCraftingVerifiedInput input, NativeCraftingInputBinding binding) =>
        input.ParticipantRole == binding.ParticipantRole && input.CharacterId == binding.CharacterId &&
        input.ContributionKey == binding.ContributionKey &&
        ((input.Context is null && binding.Context is null) ||
            (input.Context is { } actual && binding.Context is { } expected &&
                actual.RequirementId == expected.RequirementId &&
                actual.RequirementOccurrenceId == expected.RequirementOccurrenceId &&
                actual.PhaseKey == expected.PhaseKey &&
                ((actual.MechanicalContext is null && expected.MechanicalContext is null) ||
                    (actual.MechanicalContext is { } actualData && expected.MechanicalContext is { } expectedData &&
                        JsonElement.DeepEquals(actualData, expectedData)))));
    private static bool ReceiptsValid(IReadOnlyList<NativeCraftingRequirementReceipt>? receipts,
        IReadOnlyList<string> committedIds) =>
        receipts is null || (receipts.Count <= 4096 &&
            receipts.All(r => Id(r.ProcedureId) && (r.Definition is null || ReferenceValid(r.Definition)) &&
                Id(r.Outcome.InvocationId) && Id(r.Outcome.RequirementId) && Id(r.Outcome.OccurrenceId) &&
                Enum.IsDefined(r.Outcome.Phase) &&
                (r.Outcome.Phase != NativeCraftingRequirementPhase.Initiation ||
                    (r.Outcome.OccurrenceId == "gate" && r.Outcome.PhaseKey is null && r.Outcome.Satisfied == true)) &&
                (r.ParentInvocationId is null || Id(r.ParentInvocationId)) &&
                ((r.ChoiceId is null && r.ChoiceEvidenceId is null) ||
                    (Id(r.ChoiceId) && Id(r.ChoiceEvidenceId))) &&
                (r.SubstitutionId is null || (Id(r.SubstitutionId) && r.ChoiceId is null)) &&
                (r.Outcome.PhaseKey is null || Id(r.Outcome.PhaseKey)) &&
                (r.Outcome.Phase == NativeCraftingRequirementPhase.Completion
                    ? r.Outcome.CompletionBoundary is { } boundary && Enum.IsDefined(boundary)
                    : r.Outcome.CompletionBoundary is null) &&
                r.Outcome.Satisfied is not null && Id(r.Outcome.EvidenceId) && !r.Outcome.PreviouslyCommitted &&
                r.Outcome.RequiredInputs?.Count is not > 0 &&
                (r.Outcome.Inputs is null || (r.Outcome.Inputs.Count <= 512 &&
                    r.Outcome.Inputs.All(i => i.InvocationId == r.Outcome.InvocationId &&
                        Id(i.Key) && Id(i.OccurrenceId) && Id(i.EvidenceId) && Enum.IsDefined(i.Origin) &&
                        (i.EventId is null || Id(i.EventId)) && DataValid(i.Value) && InputContextValid(i.Context) &&
                        i.Context?.RequirementId == r.Outcome.RequirementId &&
                        i.Context.RequirementOccurrenceId == r.Outcome.OccurrenceId &&
                        i.Context.PhaseKey == r.Outcome.PhaseKey &&
                        committedIds.Contains(InputOccurrenceId(i.InvocationId, i.Key, i.OccurrenceId)) &&
                        committedIds.Contains(LedgerId("input-event:", i.EventId ?? i.EvidenceId))) &&
                    r.Outcome.Inputs.Select(i => (i.Key, i.OccurrenceId)).Distinct().Count() == r.Outcome.Inputs.Count))) &&
            receipts.Select(r => (r.Outcome.InvocationId, r.Outcome.RequirementId, r.Outcome.Phase,
                r.Outcome.OccurrenceId, r.Outcome.PhaseKey)).Distinct().Count() == receipts.Count);
    private static bool CompletionAllowed(NativeCraftingCompletionKind boundary, NativeCraftingExecutionKind execution,
        bool root, NativeCraftingProcedureDescriptor descriptor) => boundary switch
    {
        NativeCraftingCompletionKind.Operation or NativeCraftingCompletionKind.Stage => true,
        NativeCraftingCompletionKind.Batch => execution == NativeCraftingExecutionKind.Persistent && descriptor.AllowsPartialBatchOutputs,
        NativeCraftingCompletionKind.Invocation => execution == NativeCraftingExecutionKind.Immediate || !root,
        NativeCraftingCompletionKind.Activity => execution == NativeCraftingExecutionKind.Persistent && root,
        _ => false
    };
    private static bool MatchesCheckpoint(NativeCraftingRequirement requirement, NativeCraftingRequirementCheckpoint checkpoint) =>
        requirement.Phase == checkpoint.Phase && requirement.PhaseKey == checkpoint.PhaseKey &&
        (checkpoint.CompletionBoundary is null || CompletionDue(requirement, checkpoint.CompletionBoundary.Value));
    private static bool CompletionDue(NativeCraftingRequirement requirement, NativeCraftingCompletionKind boundary) =>
        requirement.Phase == NativeCraftingRequirementPhase.Completion &&
        (requirement.CompletionBoundary is { } explicitBoundary ? explicitBoundary == boundary :
            boundary is NativeCraftingCompletionKind.Batch or NativeCraftingCompletionKind.Invocation or NativeCraftingCompletionKind.Activity);
    private static bool ParametersValid(IReadOnlyDictionary<string, JsonElement>? values, NativeCraftingProcedureDescriptor d) =>
        values is null || (values.Count <= 128 && values.All(p => d.ParameterKeys.Contains(p.Key) && DataValid(p.Value)));
    private static bool OptionValid(NativeCraftingRequirementOption o, NativeCraftingProcedureDescriptor d,
        NativeCraftingRequirementPhase phase) =>
        d.RequirementKeys.Contains(o.MechanicKey) && d.ParticipantRoles.Contains(o.ParticipantRole) &&
        (phase == NativeCraftingRequirementPhase.Initiation ||
            (d.SupportedRequirementPhases?.TryGetValue(o.MechanicKey, out var phases) == true && phases.Contains(phase))) &&
        (o.ContributionKey is null || d.ContributionKeys?.Contains(o.ContributionKey) == true) &&
        Id(o.SubjectId) && o.MinimumRanks >= 0 && Enum.IsDefined(o.Quantifier) &&
        o.MinimumParticipants is >= 1 and <= 128 &&
        (o.MaximumParticipants is null || (o.MaximumParticipants >= o.MinimumParticipants && o.MaximumParticipants <= 128));
    private static bool ProductValid(NativeCraftingProduct p) => Id(p.ProductId) && ReferenceValid(p.Definition) &&
        p.Quantity > 0 && Enum.IsDefined(p.Kind) && ValidProperties(p.Properties) && p.Quirks.Count <= 128 &&
        p.Quirks.Select(q => q.OccurrenceId).Distinct(StringComparer.Ordinal).Count() == p.Quirks.Count &&
        p.Quirks.All(q => Id(q.OccurrenceId) && ReferenceValid(q.Definition) &&
            Id(q.OriginKind) && Id(q.OriginId) && ValidProperties(q.Properties)) &&
        (p.Kind != NativeCraftingProductKind.Recovery || Id(p.RecoverySourceId)) &&
        NativeCraftingProvenance.Valid(p);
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
    private readonly Func<string, NativeCraftingReference, NativeCraftingRecipe?> _childRecipe;
    private readonly Func<string, string, string, IReadOnlyList<NativeCraftingParticipant>?> _childParticipants;
    private readonly Func<IReadOnlyList<NativeCraftingIntermediate>> _intermediates;
    private readonly Func<IReadOnlyList<NativeCraftingStagedItemChange>> _stagedItems;
    private readonly IReadOnlyList<NativeCraftingRoleAssignment> _roles;
    private readonly Func<string, long?> _remainingHolding;
    private readonly Func<string, string, NativeResource?> _remainingPool;
    private readonly Func<IReadOnlyList<NativeCraftingResourceUse>, IReadOnlyList<NativeCraftingPoolSpend>, IReadOnlyList<NativeCraftingIntermediateUse>, bool> _recordExpenditures;
    private readonly Func<string, string, NativeCraftingInputBinding?, NativeCraftingVerifiedInput?> _readInput;
    private readonly Func<string, string, NativeCraftingInputBinding?, NativeCraftingVerifiedInput?> _inspectInput;
    private readonly Action<string> _reject;
    private readonly IReadOnlyDictionary<string, NativeCraftingParticipant> _participants;
    private readonly IReadOnlyList<NativeCraftingContributionAssignment> _contributions;
    private readonly IReadOnlyList<NativeCraftingInputOccurrence> _inputOccurrences;
    private bool _planning = true;
    private readonly Func<string, string, bool> _isInputCommitted;
    private Func<string, NativeCraftingRequirementPhase, string, string?, NativeCraftingRequirementOutcome>? _evaluateRequirement;
    private bool _evaluatingRequirement;
    private bool _compositionEnabled;
    private readonly NativeCraftingProcedureDescriptor _descriptor;
    internal NativeCraftingScope(NativeCatalogSnapshot catalog, NativeCraftingVerifiedContext context,
        Guid operationId, NativeCraftingRecipe? recipe, NativeCraftingInvocation invocation, NativeCraftingProcedureDescriptor descriptor,
        IReadOnlyDictionary<string, JsonElement>? configuration, Func<NativeCraftingInvocation, NativeCraftingStep> invoke,
        Func<string, NativeCraftingReference, NativeCraftingRecipe?> childRecipe,
        Func<string, string, string, IReadOnlyList<NativeCraftingParticipant>?> childParticipants,
        Func<IReadOnlyList<NativeCraftingIntermediate>> intermediates,
        Func<IReadOnlyList<NativeCraftingStagedItemChange>> stagedItems,
        IReadOnlyList<NativeCraftingRoleAssignment> roles, IReadOnlyList<NativeCraftingRequirement> requirements,
        Func<string, long?> remainingHolding, Func<string, string, NativeResource?> remainingPool,
        Func<IReadOnlyList<NativeCraftingResourceUse>, IReadOnlyList<NativeCraftingPoolSpend>, IReadOnlyList<NativeCraftingIntermediateUse>, bool> recordExpenditures,
        Func<string, string, NativeCraftingInputBinding?, NativeCraftingVerifiedInput?> readInput,
        Func<string, string, NativeCraftingInputBinding?, NativeCraftingVerifiedInput?> inspectInput,
        Action<string> reject, Func<string, string, bool> isInputCommitted, IReadOnlyList<NativeCraftingRequirementReceipt> committedRequirements)
    {
        Catalog = catalog; OperationId = operationId; Recipe = recipe; Invocation = invocation;
        // Preserve the original verified state without exposing unclaimed input
        // payloads or other invocations' receipts through the public context.
        Context = new(context.RulesetId, context.Fingerprint, context.CharacterId, context.StateRevision,
            context.ActivityId, context.Activity is { } activity ? activity with {
                RequirementReceipts = Array.AsReadOnly(committedRequirements.ToArray()),
                CommittedConsequenceIds = Array.AsReadOnly(activity.CommittedConsequenceIds.ToArray()),
                Intermediates = Array.AsReadOnly(activity.Intermediates.ToArray()),
                StagedItemChanges = Array.AsReadOnly((activity.StagedItemChanges ?? []).ToArray())
            } : null,
            new System.Collections.ObjectModel.ReadOnlyDictionary<string, NativeCraftingHolding>(
                context.Holdings.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal)),
            Array.AsReadOnly((context.ResourcePools ?? []).ToArray()),
            Array.AsReadOnly((context.ExistingItems ?? []).ToArray()),
            Array.AsReadOnly((context.SpellExpenditures ?? []).ToArray()));
        _participants = context.Participants;
        _contributions = (context.Contributions ?? []).Where(c => c.InvocationId == invocation.Id).ToArray();
        _inputOccurrences = (context.Inputs ?? []).Where(i => i.InvocationId == invocation.Id && descriptor.InputKeys.Contains(i.Key))
            .Select(i => new NativeCraftingInputOccurrence(i.Key, i.OccurrenceId,
                new(i.ParticipantRole, i.CharacterId, i.ContributionKey, i.Context), i.Origin, i.EvidenceId)).ToArray();
        Configuration = configuration; _descriptor = descriptor; _invoke = invoke; _childRecipe = childRecipe; _childParticipants = childParticipants; _intermediates = intermediates; _stagedItems = stagedItems;
        _roles = roles.ToArray(); Requirements = requirements.ToArray();
        _remainingHolding = remainingHolding; _remainingPool = remainingPool; _recordExpenditures = recordExpenditures;
        _readInput = readInput; _inspectInput = inspectInput; _reject = reject;
        _isInputCommitted = isInputCommitted; CommittedRequirements = Array.AsReadOnly(committedRequirements.ToArray());
    }
    public NativeCatalogSnapshot Catalog { get; }
    public Guid OperationId { get; }
    public NativeCraftingScopeContext Context { get; }
    public NativeCraftingRecipe? Recipe { get; }
    // Read-only exact authorized child definition; does not execute or qualify it.
    public NativeCraftingRecipe? GetChildRecipe(string procedure, NativeCraftingReference reference) =>
        _descriptor.ChildProcedures.Contains(procedure) ? _childRecipe(procedure, reference) : null;
    // Internal read-only projection for composing procedures; actual invocation
    // still independently validates the recipe, role scope and requirements.
    internal IReadOnlyList<NativeCraftingParticipant>? GetChildParticipants(string procedure, string invocationId, string role) =>
        _descriptor.ChildProcedures.Contains(procedure) ? _childParticipants(procedure, invocationId, role) : null;
    public NativeCraftingInvocation Invocation { get; }
    public IReadOnlyDictionary<string, JsonElement>? Configuration { get; }
    public IReadOnlyList<NativeCraftingParticipant> ParticipantsForRole(string role) =>
        _descriptor.ParticipantRoles.Contains(role)
            ? _roles.Where(r => r.Role == role).Select(r => _participants[r.CharacterId]).ToArray() : [];
    public IReadOnlyList<NativeCraftingContributionAssignment> Contributors(string key) =>
        _descriptor.ContributionKeys?.Contains(key) == true
            ? _contributions.Where(c => c.Key == key).ToArray() : [];
    public IReadOnlyList<NativeCraftingIntermediate> Intermediates => _intermediates();
    public IReadOnlyList<NativeCraftingStagedItemChange> StagedItemChanges => _stagedItems();
    // Planning may inspect without claiming; execution must explicitly claim.
    public NativeCraftingVerifiedInput? InspectInput(string key, string occurrenceId = "default",
        NativeCraftingInputBinding? binding = null)
    {
        if (!_planning) { _reject("input-inspection-outside-planning"); return null; }
        return _descriptor.InputKeys.Contains(key) ? _inspectInput(key, occurrenceId, binding) : null;
    }
    public NativeCraftingVerifiedInput? GetInput(string key, string occurrenceId = "default",
        NativeCraftingInputBinding? binding = null)
    {
        if (!_compositionEnabled || _evaluatingRequirement)
        {
            _reject("input-claim-outside-resolution");
            return null;
        }
        return _descriptor.InputKeys.Contains(key) ? _readInput(key, occurrenceId, binding) : null;
    }
    public bool IsInputOccurrenceCommitted(string key, string occurrenceId = "default") =>
        _isInputCommitted(key, occurrenceId);
    // Metadata discovery is read-only; GetInput claims the chosen occurrence.
    public IReadOnlyList<NativeCraftingInputOccurrence> InputOccurrences(string key) =>
        _descriptor.InputKeys.Contains(key)
            ? _inputOccurrences.Where(i => i.Key == key && !_isInputCommitted(i.Key, i.OccurrenceId)).ToArray()
            : [];
    public IReadOnlyList<NativeCraftingRequirementReceipt> CommittedRequirements { get; }
    public IReadOnlyList<NativeCraftingRequirementOutcome> InitiationOutcomes { get; private set; } = [];
    internal void SetInitiationOutcomes(IReadOnlyList<NativeCraftingRequirementOutcome> outcomes) =>
        InitiationOutcomes = Array.AsReadOnly(outcomes.ToArray());
    public IReadOnlyList<NativeCraftingRequirement> Requirements { get; }
    public long? RemainingHoldingQuantity(string holdingId) => _remainingHolding(holdingId);
    public NativeResource? RemainingResource(string characterId, string resourceId) =>
        _remainingPool(characterId, resourceId);
    // Record an ordered root/child expenditure before invoking another procedure.
    // Do not return the same use again in the step; duplicate identities fail.
    public bool RecordExpenditures(IReadOnlyList<NativeCraftingResourceUse>? resources = null,
        IReadOnlyList<NativeCraftingPoolSpend>? spends = null,
        IReadOnlyList<NativeCraftingIntermediateUse>? intermediateUses = null) =>
        _compositionEnabled && !_evaluatingRequirement
            ? _recordExpenditures(resources ?? [], spends ?? [], intermediateUses ?? [])
            : RejectExpenditure();
    private bool RejectExpenditure() { _reject("expenditure-outside-resolution"); return false; }
    public NativeCraftingRequirementOutcome EvaluateRequirement(string id, NativeCraftingRequirementPhase phase,
        string occurrenceId, string? phaseKey = null)
    {
        if (!_compositionEnabled || _evaluatingRequirement || _evaluateRequirement is null)
        {
            _reject("requirement-evaluation-outside-resolution");
            return new(Invocation.Id, id, phase, occurrenceId, phaseKey, new("", "", ""), [], null, null);
        }
        _evaluatingRequirement = true;
        try { return _evaluateRequirement(id, phase, occurrenceId, phaseKey); }
        finally { _evaluatingRequirement = false; }
    }
    internal NativeCraftingRequirementDecision EvaluateEvidence(Func<NativeCraftingRequirementDecision> evaluate)
    {
        var wasPlanning = _planning;
        var wasEvaluating = _evaluatingRequirement;
        _planning = false; _evaluatingRequirement = true;
        try { return evaluate(); }
        finally { _planning = wasPlanning; _evaluatingRequirement = wasEvaluating; }
    }
    internal void SetRequirementEvaluator(Func<string, NativeCraftingRequirementPhase, string, string?, NativeCraftingRequirementOutcome> evaluate) =>
        _evaluateRequirement = evaluate;
    internal void EnableComposition() { _planning = false; _compositionEnabled = true; }
    internal void DisableComposition() => _compositionEnabled = false;
    public NativeCraftingStep Invoke(NativeCraftingInvocation child) =>
        _compositionEnabled && !_evaluatingRequirement ? _invoke(child) : RejectComposition();
    private NativeCraftingStep RejectComposition()
    {
        _reject("composition-outside-resolution");
        return new(NativeCraftingPlanStatus.Unresolved, "composition-outside-resolution", [], [], []);
    }
}
