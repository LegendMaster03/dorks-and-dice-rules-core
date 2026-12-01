using System.Text.Json;

namespace RulesCore.Mechanics;

public enum NativeCraftingQuirkTransformation { Replace, AuthorizedAddition }
public sealed record NativeCraftingQuirkReworkResult(NativeCraftingPlanStatus Status, string Reason,
    NativeCraftingItemChange? ItemChange, IReadOnlyList<NativeCraftingInput> RequiredInputs,
    bool Catastrophic = false);

// Verified historical observation of the applicable allowance at the current
// item revision. This is an input payload, not a second persistent item model.
// A null payload is an independently verified absence of a prior allowance.
public sealed record NativeCraftingPriorQuirkAllowance(NativeCraftingReference? Source,
    string InvocationId, string PolicyId, NativeCraftingPotencyResult Potency, int EffectiveBoonAllowance);

public static class NativeCraftingQuirkReworking
{
    // Procedure authorizes the transformation and exact occurrence selection.
    // Never pass a client-supplied existing product or reinterpret ordinary repair.
    public static NativeCraftingQuirkReworkResult Resolve(NativeCraftingScope scope,
        string holdingId, long expectedRevision, string changeId,
        NativeCraftingQuirkTransformation transformation, IReadOnlySet<string> replaceOccurrences,
        NativeCraftingOutcome outcome, NativeCraftingQuirkPolicy policy,
        IReadOnlyList<NativeCraftingQuirkRule> rules, string attemptId,
        string selectionInputKey, string secondaryInputKey,
        IReadOnlySet<NativeCraftingReference>? recipeEligible = null,
        IReadOnlySet<NativeCraftingReference>? excluded = null,
        IReadOnlyDictionary<string, bool>? conditions = null,
        NativeCraftingInputBinding? performer = null, NativeCraftingPotencyResult? potency = null,
        string? priorAllowanceInputKey = null, string? priorAllowanceReceiptId = null,
        bool requireDurableHistory = false,
        IReadOnlySet<string>? replaceOrdinaryPropertyIds = null,
        IReadOnlyList<NativeCraftingProperty>? addOrdinaryProperties = null)
    {
        NativeCraftingQuirkReworkResult Fail(string reason) =>
            new(NativeCraftingPlanStatus.Unresolved, reason, null, []);
        if (scope is null || !NativeCraftingQuirks.Id(holdingId) ||
            !NativeCraftingQuirks.Id(changeId) || expectedRevision < 0 || policy is null ||
            replaceOccurrences is null || !Enum.IsDefined(transformation) ||
            replaceOccurrences.Any(id => !NativeCraftingQuirks.Id(id)) ||
            (transformation == NativeCraftingQuirkTransformation.AuthorizedAddition && replaceOccurrences.Count != 0) ||
            (transformation == NativeCraftingQuirkTransformation.Replace && replaceOccurrences.Count == 0 &&
                priorAllowanceReceiptId is null))
            return Fail("invalid-quirk-transformation");
        var matches = scope.Context.ExistingItems.Where(i => i.HoldingId == holdingId).ToArray();
        if (matches.Length != 1 || matches[0].Revision != expectedRevision ||
            scope.StagedItemChanges.Any(s => s.Change.HoldingId == holdingId))
            return Fail("existing-item-revision-unavailable");
        var original = matches[0].Product;
        if (!NativeCraftingQuirks.ValidProduct(original) || !NativeCraftingProvenance.Valid(original) || rules is null || rules.Count > 128 ||
            rules.Any(r => !NativeCraftingQuirks.ValidRule(r)) ||
            rules.Select(r => r.Definition.Reference).Distinct().Count() != rules.Count)
            return Fail("invalid-existing-quirk-product");
        var exactRules = rules.ToDictionary(r => r.Definition.Reference);
        if (original.Quirks.Any(q => !exactRules.TryGetValue(q.Definition, out var rule) ||
            !NativeCraftingQuirks.OccurrenceMatchesRule(q, rule)))
            return Fail("existing-quirk-effect-projection-mismatch");
        var replaced = original.Quirks.Where(q => replaceOccurrences.Contains(q.OccurrenceId)).ToArray();
        if (replaced.Length != replaceOccurrences.Count ||
            replaced.Any(q => q.OriginKind != policy.ProcedureId))
            return Fail("unauthorized-quirk-replacement");

        // A property originating from a replaced occurrence may be stored in
        // the product's property projection as well as its occurrence. Remove
        // only such exact source-bound copies. Ambiguous attribution fails closed.
        foreach (var p in original.Properties.Where(p => replaceOccurrences.Contains(p.SourceOccurrenceId)))
        {
            var occurrence = replaced.Single(q => q.OccurrenceId == p.SourceOccurrenceId);
            if (!occurrence.Properties.Any(candidate => NativeCraftingQuirks.SameProperty(candidate, p)))
                return Fail("ambiguous-replaced-property-provenance");
        }
        var retained = original with {
            Properties = original.Properties.Where(p => !replaceOccurrences.Contains(p.SourceOccurrenceId)).ToArray(),
            Quirks = original.Quirks.Where(q => !replaceOccurrences.Contains(q.OccurrenceId)).ToArray()
        };
        // Compiled callers must independently authorize the exact ordinary
        // replacement and additions. Apply them before selecting quirks, not
        // after resolution. No quirk effect may be detached or overwritten.
        var ordinaryIds = replaceOrdinaryPropertyIds ?? new HashSet<string>(StringComparer.Ordinal);
        var additions = addOrdinaryProperties ?? [];
        var ordinaryChanged = ordinaryIds.Count != 0 || additions.Count != 0;
        if (ordinaryIds.Count > 128 || additions.Count > 128 ||
            ordinaryIds.Any(id => !NativeCraftingQuirks.Id(id)) ||
            ordinaryIds.Any(id => !original.Properties.Any(p => p.PropertyId == id &&
                !original.Quirks.Any(q => q.OccurrenceId == p.SourceOccurrenceId))) ||
            additions.Any(p => p is null || original.Quirks.Any(q => q.OccurrenceId == p.SourceOccurrenceId ||
                q.Properties.Any(effect => effect.PropertyId == p.PropertyId))))
            return Fail("invalid-ordinary-property-transformation");
        if (ordinaryChanged)
        {
            retained = retained with {
                Properties = [.. retained.Properties.Where(p => !ordinaryIds.Contains(p.PropertyId)), .. additions]
            };
            if (!NativeCraftingQuirks.ValidProduct(retained) || !NativeCraftingProvenance.Valid(retained))
                return Fail("invalid-ordinary-property-projection");
        }
        // Historical allowance cannot be inferred from existing quirks, which
        // may be absent, nor from newly acquired essence. Claim the exact
        // verified item-revision observation through Foundation.
        NativeCraftingPriorQuirkAllowance? prior = null;
        NativeCraftingVerifiedInput? history = null;
        var effectivePolicy = policy;
        var effectivePotency = potency;
        if (priorAllowanceReceiptId is not null)
        {
            var receipt = NativeCraftingProvenance.ApplicableAllowance(original, priorAllowanceReceiptId, policy.ProcedureId);
            if (receipt?.Potency is not { } historical ||
                (transformation == NativeCraftingQuirkTransformation.Replace &&
                    !replaceOccurrences.SetEquals(original.Quirks.Where(q =>
                        NativeCraftingProvenance.OriginalAllowanceFor(original, q) == priorAllowanceReceiptId)
                        .Select(q => q.OccurrenceId))))
                return Fail("durable-prior-allowance-unavailable-or-replacement-mismatch");
            if (potency is not null && (!NativeCraftingPotency.ValidResult(potency) || potency.Potency != historical.Potency))
                return Fail("quirk-potency-change-unsupported");
            prior = new(receipt.Recipe, receipt.InvocationId, receipt.PolicyId, historical, receipt.EffectiveBoonAllowance);
            effectivePolicy = policy with { TotalBoonAllowance = Math.Min(policy.TotalBoonAllowance,
                Math.Min(receipt.EffectiveBoonAllowance, potency?.TotalBoonAllowance ?? receipt.EffectiveBoonAllowance)) };
            effectivePotency = historical;
        }
        else if (policy.RequiresPotencyEvidence || potency is not null || priorAllowanceInputKey is not null ||
            (original.ApplicableAllowanceReceiptIds ?? []).Any(id =>
                NativeCraftingProvenance.ApplicableAllowance(original, id, policy.ProcedureId) is not null))
        {
            // Existing durable evidence must be explicitly selected; do not
            // use legacy external history to reset or bypass its allowance.
            if ((original.ApplicableAllowanceReceiptIds ?? []).Any(id =>
                NativeCraftingProvenance.ApplicableAllowance(original, id, policy.ProcedureId) is not null))
                return Fail("durable-prior-allowance-selection-required");
            if (!NativeCraftingQuirks.Id(priorAllowanceInputKey))
                return Fail("prior-quirk-allowance-evidence-required");
            var key = priorAllowanceInputKey!;
            var historyOccurrence = "prior-allowance-" + Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                    new { holdingId, expectedRevision, original.ProductId, policy.ProcedureId, attemptId })));
            var historyBinding = new NativeCraftingInputBinding(performer?.ParticipantRole,
                performer?.CharacterId, performer?.ContributionKey,
                new NativeCraftingInputContext(performer?.Context?.RequirementId,
                    performer?.Context?.RequirementOccurrenceId, performer?.Context?.PhaseKey,
                    JsonSerializer.SerializeToElement(new { holdingId, expectedRevision, original.ProductId,
                        policy.ProcedureId, attemptId, fact = "prior-quirk-allowance" })));
            history = scope.GetInput(key, historyOccurrence, historyBinding);
            if (history is null)
            {
                if (scope.IsInputOccurrenceCommitted(key, historyOccurrence) ||
                    scope.InputOccurrences(key).Any(i => i.OccurrenceId == historyOccurrence))
                    return Fail("invalid-or-committed-allowance-evidence");
                return new(NativeCraftingPlanStatus.NeedsInput, "prior-quirk-allowance-evidence-required", null,
                    [new(key, "verified-item-quirk-allowance", OccurrenceId: historyOccurrence, Binding: historyBinding)]);
            }
            if (history.Origin != NativeCraftingInputOrigin.VerifiedEvent ||
                !NativeCraftingQuirks.Id(history.EventId ?? history.EvidenceId))
                return Fail("invalid-prior-quirk-allowance-evidence");
            if (history.Value.ValueKind == JsonValueKind.Object)
            {
                if (requireDurableHistory) return Fail("durable-prior-allowance-required");
                // Null Source is explicitly recipe-free; omission is not.
                if (!history.Value.TryGetProperty(nameof(NativeCraftingPriorQuirkAllowance.Source), out _) ||
                    !history.Value.TryGetProperty(nameof(NativeCraftingPriorQuirkAllowance.EffectiveBoonAllowance), out _))
                    return Fail("invalid-prior-quirk-allowance-evidence");
                try { prior = history.Value.Deserialize<NativeCraftingPriorQuirkAllowance>(); }
                catch (JsonException) { return Fail("invalid-prior-quirk-allowance-evidence"); }
                if (prior is null || !NativeCraftingQuirks.Id(prior.InvocationId) ||
                    !NativeCraftingQuirks.Id(prior.PolicyId) ||
                    (prior.Source is not null && !NativeCraftingQuirks.ValidReference(prior.Source)) ||
                    !NativeCraftingPotency.ValidResult(prior.Potency) ||
                    prior.EffectiveBoonAllowance < 0 || prior.EffectiveBoonAllowance > prior.Potency.TotalBoonAllowance)
                    return Fail("invalid-prior-quirk-allowance-evidence");
                // No implicit upgrade/downgrade policy. A different essence
                // potency requires a separately reviewed transformation.
                if (potency is not null && (!NativeCraftingPotency.ValidResult(potency) ||
                    potency.Potency != prior.Potency.Potency))
                    return Fail("quirk-potency-change-unsupported");
                effectivePolicy = policy with { TotalBoonAllowance = Math.Min(policy.TotalBoonAllowance,
                    Math.Min(prior.EffectiveBoonAllowance, potency?.TotalBoonAllowance ?? prior.EffectiveBoonAllowance)) };
                effectivePotency = prior.Potency;
            }
            else if (history.Value.ValueKind != JsonValueKind.Null ||
                transformation != NativeCraftingQuirkTransformation.AuthorizedAddition ||
                original.Quirks.Any(q => q.OriginKind == policy.ProcedureId))
                return Fail("prior-quirk-allowance-unavailable");
        }

        // Bind random/choice evidence to the exact existing item revision and
        // replacement authorization, not merely the retained item projection.
        var reworkBinding = new NativeCraftingInputBinding(performer?.ParticipantRole,
            performer?.CharacterId, performer?.ContributionKey,
            new NativeCraftingInputContext(performer?.Context?.RequirementId,
                performer?.Context?.RequirementOccurrenceId, performer?.Context?.PhaseKey,
                JsonSerializer.SerializeToElement(new { holdingId, expectedRevision, changeId,
                    transformation, replaceOccurrences = replaceOccurrences.Order(StringComparer.Ordinal).ToArray(),
                    priorContext = performer?.Context?.MechanicalContext, prior,
                    priorEvent = history?.EventId ?? history?.EvidenceId, currentPotency = potency, priorAllowanceReceiptId,
                    ordinaryIds = ordinaryIds.Order(StringComparer.Ordinal).ToArray(), additions })));
        var result = NativeCraftingQuirks.Resolve(scope, retained, outcome, effectivePolicy, rules,
            attemptId, selectionInputKey, secondaryInputKey, recipeEligible, excluded, conditions, reworkBinding, effectivePotency,
            priorAllowanceReceiptId, establishAllowance: prior is null);
        if (result.Status != NativeCraftingPlanStatus.Resolved || result.Catastrophic || result.Product is null)
            return new(result.Status, result.Reason, null, result.RequiredInputs, result.Catastrophic);
        if (result.Product.Quirks.Any(q => replaceOccurrences.Contains(q.OccurrenceId)))
            return Fail("reused-quirk-occurrence");
        // Ordinary changes and replaced/generated quirk effects can both
        // invalidate retained occurrences. Reject newly introduced property
        // conflicts, without reinterpreting unrelated historical eligibility.
        var originalById = original.Quirks.ToDictionary(q => q.OccurrenceId, StringComparer.Ordinal);
        if (result.Product.Quirks.Any(q =>
            originalById.TryGetValue(q.OccurrenceId, out var priorOccurrence) &&
            (ordinaryChanged || NativeCraftingDestinationEligibility.QuirkPropertiesEligible(
                exactRules[q.Definition], priorOccurrence, original)) &&
            !NativeCraftingDestinationEligibility.QuirkPropertiesEligible(exactRules[q.Definition], q, result.Product)))
            return Fail("transformation-destination-quirk-ineligible");
        return new(NativeCraftingPlanStatus.Resolved, result.Reason,
            new(changeId, holdingId, expectedRevision, result.Product), []);
    }

}

// The caller supplies already-applicable, independently verified occurrences.
// This is not an equipment, attunement, or character effect execution engine.
public sealed record NativeCraftingApplicableQuirk(string ProductId, NativeCraftingQuirkOccurrence Occurrence);
public sealed record NativeCraftingEffectStackingRule(NativeCraftingReference Effect, bool Stackable = false,
    string? NonStackingGroup = null);
public sealed record NativeCraftingQuirkEffect(string ProductId, NativeCraftingQuirkOccurrence Occurrence,
    NativeCraftingProperty Property);
public sealed record NativeCraftingEffectSelection(bool Resolved, string Reason,
    IReadOnlyList<NativeCraftingQuirkEffect> Selected, IReadOnlyList<NativeCraftingQuirkEffect> Suppressed);

public static class NativeCraftingQuirkStacking
{
    // Select at the character level in one pass across all applicable items.
    // The result is effect-reference selection only. General effect semantics,
    // including the character's actual attunement capacity, remain external.
    public static NativeCraftingEffectSelection Select(
        IReadOnlyList<NativeCraftingApplicableQuirk> applicable,
        IReadOnlyList<NativeCraftingEffectStackingRule>? authorizations = null)
    {
        NativeCraftingEffectSelection Fail(string reason) => new(false, reason, [], []);
        if (applicable is null || applicable.Count > 4096 ||
            applicable.Any(a => a is null || !NativeCraftingQuirks.Id(a.ProductId) ||
                a.Occurrence is null || !NativeCraftingQuirks.Id(a.Occurrence.OccurrenceId) ||
                !NativeCraftingQuirks.ValidReference(a.Occurrence.Definition) ||
                !NativeCraftingQuirks.Id(a.Occurrence.OriginKind) || !NativeCraftingQuirks.Id(a.Occurrence.OriginId) ||
                !NativeCraftingQuirks.ValidProperties(a.Occurrence.Properties) ||
                a.Occurrence.Properties.Any(p => p.SourceOccurrenceId != a.Occurrence.OccurrenceId)) ||
            applicable.Select(a => a.Occurrence.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != applicable.Count)
            return Fail("invalid-applicable-quirks");
        var policies = authorizations ?? [];
        if (policies.Count > 4096 ||
            policies.Any(p => p is null || !NativeCraftingQuirks.ValidReference(p.Effect) ||
                (p.NonStackingGroup is not null && (!NativeCraftingQuirks.Id(p.NonStackingGroup) || p.Stackable))) ||
            policies.Select(p => p.Effect).Distinct().Count() != policies.Count)
            return Fail("invalid-effect-stacking-policy");

        // A per-revision exception must not bypass the stable effect identity.
        // Cross-revision equivalence/stacking needs a general effect decision.
        if (applicable.SelectMany(a => a.Occurrence.Properties).Select(p => p.Definition)
            .GroupBy(r => (r.SourceId, r.DefinitionId))
            .Any(g => g.Select(r => r.Revision).Distinct(StringComparer.Ordinal).Count() > 1))
            return Fail("general-effect-revision-semantics-unresolved");
        var byEffect = policies.ToDictionary(p => p.Effect);
        var selected = new List<NativeCraftingQuirkEffect>();
        var suppressed = new List<NativeCraftingQuirkEffect>();
        var groups = new Dictionary<(string Kind, string Source, string Id), NativeCraftingQuirkEffect>();
        foreach (var a in applicable.OrderBy(a => a.ProductId, StringComparer.Ordinal)
            .ThenBy(a => a.Occurrence.OccurrenceId, StringComparer.Ordinal))
        {
            foreach (var p in a.Occurrence.Properties.OrderBy(p => p.PropertyId, StringComparer.Ordinal))
            {
                var effect = new NativeCraftingQuirkEffect(a.ProductId, a.Occurrence, p);
                var authorization = byEffect.GetValueOrDefault(p.Definition);
                if (authorization?.Stackable == true) { selected.Add(effect); continue; }
                var key = authorization?.NonStackingGroup is string group
                    ? ("group", "", group)
                    : ("effect", p.Definition.SourceId, p.Definition.DefinitionId);
                if (groups.TryGetValue(key, out var prior))
                {
                    // No arbitrary winner among mechanically distinct effects.
                    // A general effect owner must resolve differing versions or parameters.
                    if (prior.Property.Definition != p.Definition ||
                        (prior.Property.Value is null ? p.Value is not null :
                            p.Value is null || !System.Text.Json.JsonElement.DeepEquals(
                                prior.Property.Value.Value, p.Value.Value)))
                        return Fail("general-effect-stacking-semantics-unresolved");
                    suppressed.Add(effect);
                }
                else { groups.Add(key, effect); selected.Add(effect); }
            }
        }
        return new(true, "effect-references-selected-general-application-required", selected, suppressed);
    }
}
