using System.Text.Json;

namespace RulesCore.Mechanics;

public enum NativeCraftingQuirkTransformation { Replace, AuthorizedAddition }
public sealed record NativeCraftingQuirkReworkResult(NativeCraftingPlanStatus Status, string Reason,
    NativeCraftingItemChange? ItemChange, IReadOnlyList<NativeCraftingInput> RequiredInputs,
    bool Catastrophic = false);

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
        NativeCraftingInputBinding? performer = null, NativeCraftingPotencyResult? potency = null)
    {
        NativeCraftingQuirkReworkResult Fail(string reason) =>
            new(NativeCraftingPlanStatus.Unresolved, reason, null, []);
        if (scope is null || !NativeCraftingQuirks.Id(holdingId) ||
            !NativeCraftingQuirks.Id(changeId) || expectedRevision < 0 || policy is null ||
            replaceOccurrences is null || !Enum.IsDefined(transformation) ||
            replaceOccurrences.Any(id => !NativeCraftingQuirks.Id(id)) ||
            (transformation == NativeCraftingQuirkTransformation.AuthorizedAddition && replaceOccurrences.Count != 0) ||
            (transformation == NativeCraftingQuirkTransformation.Replace && replaceOccurrences.Count == 0))
            return Fail("invalid-quirk-transformation");
        var matches = scope.Context.ExistingItems.Where(i => i.HoldingId == holdingId).ToArray();
        if (matches.Length != 1 || matches[0].Revision != expectedRevision ||
            scope.StagedItemChanges.Any(s => s.Change.HoldingId == holdingId))
            return Fail("existing-item-revision-unavailable");
        var original = matches[0].Product;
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
            if (!occurrence.Properties.Any(candidate => SameProperty(candidate, p)))
                return Fail("ambiguous-replaced-property-provenance");
        }
        var retained = original with {
            Properties = original.Properties.Where(p => !replaceOccurrences.Contains(p.SourceOccurrenceId)).ToArray(),
            Quirks = original.Quirks.Where(q => !replaceOccurrences.Contains(q.OccurrenceId)).ToArray()
        };
        // Bind random/choice evidence to the exact existing item revision and
        // replacement authorization, not merely the retained item projection.
        var reworkBinding = new NativeCraftingInputBinding(performer?.ParticipantRole,
            performer?.CharacterId, performer?.ContributionKey,
            new NativeCraftingInputContext(performer?.Context?.RequirementId,
                performer?.Context?.RequirementOccurrenceId, performer?.Context?.PhaseKey,
                JsonSerializer.SerializeToElement(new { holdingId, expectedRevision, changeId,
                    transformation, replaceOccurrences = replaceOccurrences.Order(StringComparer.Ordinal).ToArray(),
                    priorContext = performer?.Context?.MechanicalContext })));
        var result = NativeCraftingQuirks.Resolve(scope, retained, outcome, policy, rules,
            attemptId, selectionInputKey, secondaryInputKey, recipeEligible, excluded, conditions, reworkBinding, potency);
        if (result.Status != NativeCraftingPlanStatus.Resolved || result.Catastrophic || result.Product is null)
            return new(result.Status, result.Reason, null, result.RequiredInputs, result.Catastrophic);
        if (result.Product.Quirks.Any(q => replaceOccurrences.Contains(q.OccurrenceId)))
            return Fail("reused-quirk-occurrence");
        return new(NativeCraftingPlanStatus.Resolved, result.Reason,
            new(changeId, holdingId, expectedRevision, result.Product), []);
    }

    private static bool SameProperty(NativeCraftingProperty a, NativeCraftingProperty b) =>
        a.PropertyId == b.PropertyId && a.Definition == b.Definition &&
        a.SourceOccurrenceId == b.SourceOccurrenceId &&
        (a.Value is null ? b.Value is null : b.Value is not null &&
            System.Text.Json.JsonElement.DeepEquals(a.Value.Value, b.Value.Value));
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
                a.Occurrence.Properties is null || a.Occurrence.Properties.Count > 128 ||
                a.Occurrence.Properties.Any(p => p is null ||
                    !NativeCraftingQuirks.ValidReference(p.Definition) ||
                    !NativeCraftingQuirks.Id(p.PropertyId) ||
                    p.SourceOccurrenceId != a.Occurrence.OccurrenceId) ||
                a.Occurrence.Properties.Select(p => p.PropertyId).Distinct(StringComparer.Ordinal).Count() != a.Occurrence.Properties.Count) ||
            applicable.Select(a => a.Occurrence.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != applicable.Count)
            return Fail("invalid-applicable-quirks");
        var policies = authorizations ?? [];
        if (policies.Count > 4096 ||
            policies.Any(p => p is null || !NativeCraftingQuirks.ValidReference(p.Effect) ||
                (p.NonStackingGroup is not null && (!NativeCraftingQuirks.Id(p.NonStackingGroup) || p.Stackable))) ||
            policies.Select(p => p.Effect).Distinct().Count() != policies.Count)
            return Fail("invalid-effect-stacking-policy");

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
