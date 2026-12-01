using System.Security.Cryptography;
using System.Text.Json;

namespace RulesCore.Mechanics;

public sealed partial class NativeEnchantingProcedure
{
    private const string MaterialFacts = "enchanting-material-facts";
    private const string MaterialApplicability = "enchanting-material-applicability";
    private const string QuirkConditions = "enchanting-quirk-conditions";

    private static string FactOccurrence(string prefix, object value) =>
        prefix + "-" + Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    // Qualification only. Recipe remains responsible for selection, exact
    // references, applicability requirements and resource allocation.
    private NativeCraftingMaterialPlan PlanMaterials(NativeCraftingScope scope,
        IReadOnlyList<NativeCraftingMaterialRequirement> requirements,
        IReadOnlyList<NativeCraftingMaterialAllocation> allocations, string checkpoint,
        out NativeCraftingStep? interaction)
    {
        var actor = scope.ParticipantsForRole(Role).Single();
        var requests = new Dictionary<(string, string), NativeCraftingInput>();
        bool invalid = false;
        NativeCraftingVerifiedInput? Read(string key, string occurrence, object mechanical, string kind)
        {
            var binding = new NativeCraftingInputBinding(Role, actor.CharacterId, Context: new(
                MechanicalContext: JsonSerializer.SerializeToElement(mechanical)));
            var evidence = scope.GetInput(key, occurrence, binding);
            if (evidence is null)
            {
                if (scope.InputOccurrences(key).Any(i => i.OccurrenceId == occurrence) ||
                    scope.IsInputOccurrenceCommitted(key, occurrence)) invalid = true;
                else requests.TryAdd((key, occurrence), new(key, kind, OccurrenceId: occurrence, Binding: binding));
                return null;
            }
            if (evidence.Origin != NativeCraftingInputOrigin.VerifiedEvent)
            {
                invalid = true;
                return null;
            }
            return evidence;
        }

        NativeCraftingMaterialFacts? Facts(NativeCraftingMaterialAllocation allocation)
        {
            var definition = allocation.ProducerInvocationId is { } producer
                ? scope.Intermediates.SingleOrDefault(i => i.InvocationId == producer &&
                    i.Product.ProductId == allocation.MaterialId)?.Product.Definition
                : scope.Context.Holdings.GetValueOrDefault(allocation.MaterialId)?.Definition;
            if (definition is null) { invalid = true; return null; }
            var materialRevision = allocation.ProducerInvocationId is null
                ? scope.Context.ExistingItems.SingleOrDefault(i => i.HoldingId == allocation.MaterialId)?.Revision : null;
            var context = new { recipe = scope.Recipe!.Reference, operation = scope.OperationId,
                actor.StateRevision, checkpoint, allocation, definition, materialRevision };
            var evidence = Read(MaterialFacts, FactOccurrence("material", context), context, "verified-material-facts");
            if (evidence is null) return null;
            if (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingMaterialFacts>(evidence.Value, out var facts) ||
                facts is null || facts.EvidenceId != evidence.EvidenceId)
            {
                invalid = true;
                return null;
            }
            return facts;
        }

        bool Projection(NativeCraftingMaterialBinding binding) =>
            binding.Product is { } p && NativeCraftingQuirks.ValidProduct(p) &&
            NativeCraftingProvenance.Valid(p) && p.Quirks.All(q =>
                _rules.Count(r => r.Definition.Reference == q.Definition &&
                    NativeCraftingQuirks.ValidRule(r) && NativeCraftingQuirks.OccurrenceMatchesRule(q, r)) == 1);

        bool? Applicable(NativeCraftingMaterialBinding material, NativeCraftingProperty property,
            NativeCraftingQuirkOccurrence? quirk)
        {
            var revision = material.Allocation.ProducerInvocationId is null
                ? scope.Context.ExistingItems.SingleOrDefault(i => i.HoldingId == material.Allocation.MaterialId)?.Revision : null;
            var context = new { recipe = scope.Recipe!.Reference, operation = scope.OperationId,
                actor.StateRevision, checkpoint, material.Allocation, material.Definition,
                product = material.Product?.ProductId, revision, property, quirk };
            var evidence = Read(MaterialApplicability, FactOccurrence("applicability", context), context,
                "verified-material-property-applicability");
            if (evidence is null) return null;
            if (evidence.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                invalid = true;
                return null;
            }
            return evidence.Value.GetBoolean();
        }

        var plan = NativeCraftingRecipeMaterials.Plan(scope, requirements, allocations, Facts, Projection, Applicable);
        interaction = invalid ? Stop("enchanting-material-evidence-invalid") :
            requests.Count > 0 ? new(NativeCraftingPlanStatus.NeedsInput, "enchanting-material-evidence-required",
                [], [], requests.Values.ToArray()) : null;
        return plan;
    }

    private NativeCraftingStep? ResolveQuirkConditions(NativeCraftingScope scope,
        NativeEnchantingRecipeProfile profile, NativeEnchantingSelection selection,
        NativeCraftingExistingItem? target, NativeCraftingProduct product, NativeCraftingOutcome outcome,
        out IReadOnlyDictionary<string, bool>? conditions)
    {
        conditions = null;
        if (outcome.Catastrophic || (outcome.Boons == 0 && outcome.Flaws == 0)) return null;
        // The compiled rules own which condition keys exist. Include all
        // authored eligible candidates, including nested/fallback selections.
        // A verified false is distinct from an unknown environmental fact.
        var keys = _rules.Where(r => profile.EligibleQuirks.Contains(r.Definition.Reference) &&
            r.Pools.Contains(profile.QuirkPool, StringComparer.Ordinal))
            .SelectMany(r => r.RequiredConditions ?? new HashSet<string>())
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (keys.Length == 0) return null;
        if (keys.Length > 128 || keys.Any(k => !Id(k))) return Stop("enchanting-condition-policy-unresolved");
        var actor = scope.ParticipantsForRole(Role).Single();
        var context = new { recipe = scope.Recipe!.Reference, operation = scope.OperationId,
            actor.StateRevision, selection, product, target, outcome, keys };
        var binding = new NativeCraftingInputBinding(Role, actor.CharacterId, Context: new(
            MechanicalContext: JsonSerializer.SerializeToElement(context)));
        var occurrence = FactOccurrence("conditions", context);
        var input = scope.GetInput(QuirkConditions, occurrence, binding);
        if (input is null)
            return scope.InputOccurrences(QuirkConditions).Any(i => i.OccurrenceId == occurrence) ||
                scope.IsInputOccurrenceCommitted(QuirkConditions, occurrence)
                ? Stop("enchanting-condition-evidence-invalid")
                : new(NativeCraftingPlanStatus.NeedsInput, "enchanting-condition-evidence-required", [], [],
                    [new(QuirkConditions, "verified-quirk-conditions", OccurrenceId: occurrence, Binding: binding)]);
        if (input.Origin != NativeCraftingInputOrigin.VerifiedEvent ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<Dictionary<string, bool>>(input.Value, out var facts) ||
            facts is null || !facts.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(keys))
            return Stop("enchanting-condition-evidence-invalid");
        conditions = facts;
        return null;
    }
}
