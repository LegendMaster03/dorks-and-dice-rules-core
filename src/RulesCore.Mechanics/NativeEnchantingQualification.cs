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

    // A receipt identifies historical production, not an automatic quirk or
    // allowance. A plain manufactured component may be consumed only with
    // explicit evidence for its exact allocation and verified projection.
    // Original receipts remain historical source facts; a different new
    // product does not acquire their allowance or occurrence identity.
    private NativeCraftingStep? ResolveMaterialHistoryDisposition(NativeCraftingScope scope,
        NativeCraftingMaterialPlan plan, string checkpoint, IReadOnlyList<string>? consumeQualityMaterials = null)
    {
        var actor = scope.ParticipantsForRole(Role).Single();
        var required = new List<NativeCraftingInput>();
        foreach (var material in plan.Materials.Where(m => !m.Reusable && m.Product is not null))
        {
            var product = material.Product!;
            if (!NativeCraftingQuirks.ValidProduct(product) || !NativeCraftingProvenance.Valid(product))
                return Stop("enchanting-property-propagation-unresolved");
            var qualityBearing = product.Quirks.Count != 0 || (product.ApplicableAllowanceReceiptIds ?? []).Count != 0 ||
                (product.ProductionReceipts ?? []).Any(r => r.Potency is not null ||
                    r.GeneratedOccurrenceIds.Count != 0 || r.ProcedureId != "manufacturing");
            // Only explicitly authored whole consumption can extinguish live
            // quality state. Do not interpret a selected ingredient as permission
            // to erase or move its quirks/allowances. History remains evidence.
            if (qualityBearing)
            {
                var allocation = material.Allocation;
                if (consumeQualityMaterials?.Contains(allocation.RequirementId, StringComparer.Ordinal) != true ||
                    allocation.Quantity != product.Quantity || allocation.RetainedQuantity != 0 ||
                    plan.Materials.Count(m => m.Allocation.MaterialId == allocation.MaterialId &&
                        m.Allocation.ProducerInvocationId == allocation.ProducerInvocationId) != 1 ||
                    product.Quirks.Any(q => _rules.Count(r => r.Definition.Reference == q.Definition &&
                        NativeCraftingQuirks.ValidRule(r) && NativeCraftingQuirks.OccurrenceMatchesRule(q, r)) != 1))
                    return Stop("enchanting-quality-material-disposition-unresolved");
                var exactDebit = allocation.ProducerInvocationId is { } producer
                    ? product.ProductId == allocation.MaterialId && plan.IntermediateUses.Count(u =>
                        u.UseId == allocation.UseId && u.InvocationId == producer &&
                        u.ProductId == allocation.MaterialId && u.Quantity == product.Quantity) == 1
                    : plan.Resources.Count(u => u.UseId == allocation.UseId && u.HoldingId == allocation.MaterialId &&
                        u.ConsumedQuantity == product.Quantity && u.RetainedQuantity == 0) == 1;
                if (!exactDebit) return Stop("enchanting-quality-material-debit-unresolved");
            }
            else if ((product.ProductionReceipts ?? []).Count == 0) continue;
            var revision = material.Allocation.ProducerInvocationId is null
                ? scope.Context.ExistingItems.SingleOrDefault(i => i.HoldingId == material.Allocation.MaterialId)?.Revision : null;
            var context = new { recipe = scope.Recipe!.Reference, operation = scope.OperationId,
                actor.StateRevision, checkpoint, material, revision, qualityBearing,
                disposition = qualityBearing ? "consume-entire-source-quality" : "consume-ordinary-component" };
            var occurrence = FactOccurrence("consume-component", context);
            var binding = new NativeCraftingInputBinding(Role, actor.CharacterId, Context: new(
                MechanicalContext: JsonSerializer.SerializeToElement(context)));
            var input = scope.GetInput(MaterialDisposition, occurrence, binding);
            if (input is null)
            {
                if (scope.InputOccurrences(MaterialDisposition).Any(i => i.OccurrenceId == occurrence) ||
                    scope.IsInputOccurrenceCommitted(MaterialDisposition, occurrence))
                    return Stop("enchanting-material-disposition-evidence-invalid");
                required.Add(new(MaterialDisposition, "verified-material-disposition",
                    OccurrenceId: occurrence, Binding: binding));
                continue;
            }
            if (input.Origin != NativeCraftingInputOrigin.VerifiedEvent ||
                input.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return Stop("enchanting-material-disposition-evidence-invalid");
            if (!input.Value.GetBoolean()) return Stop("enchanting-material-disposition-denied");
        }
        return required.Count == 0 ? null : new(NativeCraftingPlanStatus.NeedsInput,
            "enchanting-material-disposition-required", [], [], required);
    }

    // Distinct verified events establish source applicability, explicit
    // quantity-specific attribute derivation and destination eligibility.
    // No client bool or generic material qualification grants copying.
    private sealed class DerivationEvidence(NativeCraftingScope scope, NativeCraftingParticipant actor)
    {
        private readonly Dictionary<string, NativeCraftingInput> _requests = new(StringComparer.Ordinal);
        private readonly Dictionary<string, bool?> _decisions = new(StringComparer.Ordinal);
        private bool _invalid;
        public bool? Read(string phase, NativeCraftingMaterialBinding? source,
            NativeCraftingProperty property, NativeCraftingProduct? destination)
        {
            var revision = source?.Allocation.ProducerInvocationId is null && source is not null
                ? scope.Context.ExistingItems.SingleOrDefault(i => i.HoldingId == source.Allocation.MaterialId)?.Revision : null;
            var context = new { recipe = scope.Recipe!.Reference, operation = scope.OperationId,
                actor.StateRevision, phase, source, revision, property, destination };
            var occurrence = FactOccurrence("derive", context);
            if (_decisions.TryGetValue(occurrence, out var decision)) return decision;
            var binding = new NativeCraftingInputBinding(Role, actor.CharacterId, Context: new(
                MechanicalContext: JsonSerializer.SerializeToElement(context)));
            var input = scope.GetInput(MaterialDerivation, occurrence, binding);
            if (input is null)
            {
                if (scope.InputOccurrences(MaterialDerivation).Any(i => i.OccurrenceId == occurrence) ||
                    scope.IsInputOccurrenceCommitted(MaterialDerivation, occurrence)) _invalid = true;
                else _requests.TryAdd(occurrence, new(MaterialDerivation, "verified-material-derivation",
                    OccurrenceId: occurrence, Binding: binding));
                return _decisions[occurrence] = null;
            }
            if (input.Origin != NativeCraftingInputOrigin.VerifiedEvent ||
                input.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                _invalid = true;
                return _decisions[occurrence] = null;
            }
            return _decisions[occurrence] = input.Value.GetBoolean();
        }
        public NativeCraftingStep? Interaction() => _invalid ? Stop("enchanting-derivation-evidence-invalid") :
            _requests.Count != 0 ? new(NativeCraftingPlanStatus.NeedsInput, "enchanting-derivation-evidence-required",
                [], [], _requests.Values.ToArray()) : null;
    }

    private NativeCraftingStep? ResolveMaterialDerivations(NativeCraftingScope scope,
        NativeCraftingParticipant actor, NativeCraftingRecipeProductDefinition authored,
        NativeCraftingMaterialPlan plan, NativeCraftingProduct destination, out NativeCraftingProperty[] derived)
    {
        derived = [];
        var selections = (authored.Properties ?? []).Where(p => p.Derivation.Key == MaterialProperty)
            .Select(p => new NativeCraftingOrdinaryPropertyDerivation(
                p.Derivation.Parameters!["useId"].GetString()!, p.Derivation.Parameters["propertyId"].GetString()!,
                authored.Id, p.Id, p.Definition)).ToArray();
        // Every ordinary attribute on consumed material must have an exact
        // authored disposition. No unspecified property loss is authorized.
        if (plan.Materials.Any(m => !m.Reusable && m.Product is { } product &&
            product.Properties.Any(p => !product.Quirks.Any(q => q.OccurrenceId == p.SourceOccurrenceId) &&
                !selections.Any(s => s.UseId == m.Allocation.UseId &&
                s.SourcePropertyId == p.PropertyId && s.Definition == p.Definition))))
            return Stop("enchanting-property-propagation-unresolved");
        if (selections.Length == 0) return null;
        var evidence = new DerivationEvidence(scope, actor);
        var result = NativeCraftingDestinationEligibility.DeriveOrdinaryProperties(plan, selections,
            new Dictionary<string, NativeCraftingProduct> { [authored.Id] = destination },
            (source, property) => evidence.Read("source-applicable", source, property, null),
            (source, property, product) => evidence.Read("derivation-authorized", source, property, product),
            (property, product) => evidence.Read("destination-eligible", null, property, product));
        if (evidence.Interaction() is { } pending) return pending;
        if (result is null) return Stop("enchanting-derivation-unresolved");
        derived = selections.Select(s => result[authored.Id].Properties.Single(p =>
            p.PropertyId == s.DestinationPropertyId)).ToArray();
        return null;
    }

    private NativeCraftingStep? ValidateDerivedDestinations(NativeCraftingScope scope,
        NativeCraftingParticipant actor, NativeCraftingProduct destination, NativeCraftingProperty[] derived)
    {
        if (derived.Length == 0) return null;
        var evidence = new DerivationEvidence(scope, actor);
        var allowed = true;
        foreach (var property in derived)
        {
            if (evidence.Read("final-destination-eligible", null, property, destination with {
                Properties = destination.Properties.Where(p => p.PropertyId != property.PropertyId).ToArray()
            }) != true) allowed = false;
        }
        return evidence.Interaction() ?? (allowed ? null : Stop("enchanting-final-derivation-ineligible"));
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
