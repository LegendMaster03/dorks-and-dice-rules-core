using System.Security.Cryptography;
using System.Text.Json;
using System.Text;

namespace RulesCore.Mechanics;

public enum NativeCraftingQuirkKind { Boon, Flaw }
public enum NativeCraftingQuirkExhaustion { Unresolved, Skip }
public enum NativeCraftingQuirkSelectionMode { WeightedEvent, AuthorizedChoice }
// Rules supplement the Foundation definition with procedure-owned selection
// metadata. They never substitute a new effect definition or inventory model.
public sealed record NativeCraftingQuirkRule(
    NativeCraftingQuirkDefinition Definition, NativeCraftingQuirkKind Kind,
    int Weight, IReadOnlySet<string> Pools, bool Repeatable = false,
    IReadOnlySet<NativeCraftingReference>? RequiredProperties = null,
    IReadOnlySet<NativeCraftingReference>? ForbiddenProperties = null,
    IReadOnlySet<string>? RequiredConditions = null,
    IReadOnlyList<string>? SecondaryOptions = null,
    NativeCraftingReference? SecondaryEffect = null,
    NativeCraftingQuirkSelectionMode SecondaryMode = NativeCraftingQuirkSelectionMode.WeightedEvent,
    int AdditionalBoons = 0, int AdditionalFlaws = 0,
    int? MinimumPotency = null, int? MaximumPotency = null,
    NativeCraftingReference? InapplicableFallback = null);

public sealed record NativeCraftingQuirkPolicy(string Id, string ProcedureId, string Pool,
    int AbsoluteQuirkLimit, int TotalBoonAllowance,
    NativeCraftingQuirkExhaustion Exhaustion = NativeCraftingQuirkExhaustion.Unresolved,
    NativeCraftingQuirkSelectionMode SelectionMode = NativeCraftingQuirkSelectionMode.WeightedEvent,
    bool RequiresPotencyEvidence = false);

// Only resolved results contain a product. Catastrophic is an outcome, not
// an instruction to destroy the item or spend a holding.
public sealed record NativeCraftingQuirkResult(NativeCraftingPlanStatus Status, string Reason,
    NativeCraftingProduct? Product, IReadOnlyList<NativeCraftingInput> RequiredInputs,
    bool Catastrophic = false);

public static class NativeCraftingQuirks
{
    internal static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 200;
    internal static bool ValidReference(NativeCraftingReference? value) =>
        value is not null && Id(value.DefinitionId) && Id(value.SourceId) && Id(value.Revision);
    private static string Hash<T>(T value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))));
    internal static bool ValidProperties(IReadOnlyList<NativeCraftingProperty>? properties) =>
        properties is not null && properties.Count <= 128 &&
        properties.All(p => p is not null && Id(p.PropertyId) && ValidReference(p.Definition) &&
            Id(p.SourceOccurrenceId) && (p.Value is null ||
                (p.Value.Value.ValueKind != JsonValueKind.Undefined && p.Value.Value.GetRawText().Length <= 65536))) &&
        properties.Select(p => p.PropertyId).Distinct(StringComparer.Ordinal).Count() == properties.Count;

    private static (string, string) StableId(NativeCraftingReference reference) =>
        (reference.SourceId, reference.DefinitionId);

    public static bool ValidRule(NativeCraftingQuirkRule? rule) =>
        rule is not null && rule.Definition is not null && ValidReference(rule.Definition.Reference) &&
        Enum.IsDefined(rule.Kind) && rule.Weight is >= 1 and <= 1000000 &&
        rule.Pools is { Count: > 0 and <= 128 } && rule.Pools.All(Id) &&
        rule.Definition.EffectDefinitions is { Count: <= 128 } &&
        rule.Definition.EffectDefinitions.All(ValidReference) &&
        rule.Definition.EffectDefinitions.Distinct().Count() == rule.Definition.EffectDefinitions.Count &&
        (rule.RequiredProperties is null || (rule.RequiredProperties.Count <= 128 && rule.RequiredProperties.All(ValidReference))) &&
        (rule.ForbiddenProperties is null || (rule.ForbiddenProperties.Count <= 128 && rule.ForbiddenProperties.All(ValidReference))) &&
        (rule.RequiredProperties is null || rule.ForbiddenProperties is null ||
            !rule.RequiredProperties.Overlaps(rule.ForbiddenProperties)) &&
        (rule.RequiredConditions is null || (rule.RequiredConditions.Count <= 128 && rule.RequiredConditions.All(Id))) &&
        (rule.SecondaryOptions is null ? rule.SecondaryEffect is null :
            rule.SecondaryOptions.Count is > 0 and <= 128 && rule.SecondaryOptions.All(Id) &&
            rule.SecondaryOptions.Distinct(StringComparer.Ordinal).Count() == rule.SecondaryOptions.Count &&
            rule.SecondaryEffect is not null && rule.Definition.EffectDefinitions.Contains(rule.SecondaryEffect)) &&
        Enum.IsDefined(rule.SecondaryMode) &&
        rule.AdditionalBoons is >= 0 and <= 128 && rule.AdditionalFlaws is >= 0 and <= 128 &&
        rule.AdditionalBoons + rule.AdditionalFlaws <= 128 &&
        rule.MinimumPotency is null or >= 0 && rule.MaximumPotency is null or >= 0 &&
        (rule.MinimumPotency is null || rule.MaximumPotency is null || rule.MinimumPotency <= rule.MaximumPotency) &&
        (rule.InapplicableFallback is null || (ValidReference(rule.InapplicableFallback) &&
            StableId(rule.InapplicableFallback) != StableId(rule.Definition.Reference)));

    // Exact pool order is canonical: revisions are pinned, identity is stable
    // across revisions of the same source. Do not roll again on an empty pool.
    public static NativeCraftingQuirkRule? WeightedAt(
        IReadOnlyList<NativeCraftingQuirkRule> eligible, int ticket)
    {
        if (eligible is null || eligible.Count > 128 || eligible.Any(r => !ValidRule(r)) ||
            eligible.Select(r => StableId(r.Definition.Reference)).Distinct().Count() != eligible.Count ||
            ticket < 1) return null;
        foreach (var rule in Ordered(eligible))
        {
            if (ticket <= rule.Weight) return rule;
            ticket -= rule.Weight;
        }
        return null;
    }

    private static IEnumerable<NativeCraftingQuirkRule> Ordered(IEnumerable<NativeCraftingQuirkRule> rules) =>
        rules.OrderBy(r => r.Definition.Reference.SourceId, StringComparer.Ordinal)
            .ThenBy(r => r.Definition.Reference.DefinitionId, StringComparer.Ordinal)
            .ThenBy(r => r.Definition.Reference.Revision, StringComparer.Ordinal);

    private static NativeCraftingReference[] OrderedReferences(IEnumerable<NativeCraftingReference>? references) =>
        (references ?? []).OrderBy(r => r.SourceId, StringComparer.Ordinal)
            .ThenBy(r => r.DefinitionId, StringComparer.Ordinal).ThenBy(r => r.Revision, StringComparer.Ordinal).ToArray();

    // Canonicalize unordered eligibility facts and rule metadata. Evidence is
    // invalidated by changes to the mechanical policy, not by enumeration order.
    private static string RuleHash(NativeCraftingQuirkRule rule) => Hash(new {
        rule.Definition.Reference, Effects = rule.Definition.EffectDefinitions,
        rule.Kind, rule.Weight, Pools = rule.Pools.Order(StringComparer.Ordinal).ToArray(), rule.Repeatable,
        Required = OrderedReferences(rule.RequiredProperties), Forbidden = OrderedReferences(rule.ForbiddenProperties),
        Conditions = (rule.RequiredConditions ?? new HashSet<string>()).Order(StringComparer.Ordinal).ToArray(),
        rule.SecondaryOptions, rule.SecondaryEffect, rule.SecondaryMode, rule.AdditionalBoons,
        rule.AdditionalFlaws, rule.MinimumPotency, rule.MaximumPotency, rule.InapplicableFallback });

    internal static bool SameProperty(NativeCraftingProperty a, NativeCraftingProperty b) =>
        a.PropertyId == b.PropertyId && a.Definition == b.Definition && a.SourceOccurrenceId == b.SourceOccurrenceId &&
        (a.Value is null ? b.Value is null : b.Value is not null && JsonElement.DeepEquals(a.Value.Value, b.Value.Value));

    internal static bool ValidProduct(NativeCraftingProduct? product) =>
        product is not null && Id(product.ProductId) && ValidReference(product.Definition) && product.Quantity > 0 &&
        Enum.IsDefined(product.Kind) && ValidProperties(product.Properties) && product.Quirks is { Count: <= 128 } &&
        product.Quirks.All(q => q is not null && Id(q.OccurrenceId) && ValidReference(q.Definition) &&
            Id(q.OriginKind) && Id(q.OriginId) && ValidProperties(q.Properties) &&
            q.Properties.All(p => p.SourceOccurrenceId == q.OccurrenceId)) &&
        product.Quirks.Select(q => q.OccurrenceId).Distinct(StringComparer.Ordinal).Count() == product.Quirks.Count &&
        product.Quirks.SelectMany(q => q.Properties).Select(p => p.PropertyId).Distinct(StringComparer.Ordinal).Count() ==
            product.Quirks.Sum(q => q.Properties.Count) &&
        product.Properties.All(p => product.Quirks.All(q =>
            (p.SourceOccurrenceId != q.OccurrenceId && !q.Properties.Any(x => x.PropertyId == p.PropertyId)) ||
            q.Properties.Any(x => SameProperty(x, p))));

    internal static bool OccurrenceMatchesRule(NativeCraftingQuirkOccurrence occurrence, NativeCraftingQuirkRule rule) =>
        occurrence.Definition == rule.Definition.Reference &&
        occurrence.Properties.Count == rule.Definition.EffectDefinitions.Count &&
        rule.Definition.EffectDefinitions.All(e => occurrence.Properties.Count(p => p.Definition == e) == 1) &&
        occurrence.Properties.All(p => p.Definition == rule.SecondaryEffect
            ? p.Value is { ValueKind: JsonValueKind.String } value && rule.SecondaryOptions!.Contains(value.GetString()!, StringComparer.Ordinal)
            : p.Value is null);

    // Called exclusively from a compiled procedure's Resolve. Policy, rules,
    // eligibility, operation identity and evidence binding must come from
    // verified/authorized recipe and procedure logic, not a transport request.
    // One invocation resolves its complete quirk selection in one root plan.
    public static NativeCraftingQuirkResult Resolve(NativeCraftingScope scope,
        NativeCraftingProduct product, NativeCraftingOutcome outcome,
        NativeCraftingQuirkPolicy policy, IReadOnlyList<NativeCraftingQuirkRule> rules,
        string attemptId, string selectionInputKey, string secondaryInputKey,
        IReadOnlySet<NativeCraftingReference>? recipeEligible = null,
        IReadOnlySet<NativeCraftingReference>? excluded = null,
        IReadOnlyDictionary<string, bool>? conditions = null,
        NativeCraftingInputBinding? performer = null, NativeCraftingPotencyResult? potency = null,
        string? originalAllowanceReceiptId = null, bool establishAllowance = true) =>
        ResolveCore(scope, product, outcome, policy, rules, attemptId, selectionInputKey, secondaryInputKey,
            recipeEligible, excluded, conditions, performer, potency, originalAllowanceReceiptId, establishAllowance);

    /// <summary>Validate the existing projection using the same exact rules and
    /// scoped limits as production. No selection, new receipt, or allowance.</summary>
    internal static NativeCraftingQuirkResult ValidateExisting(NativeCraftingScope scope,
        NativeCraftingProduct product, NativeCraftingQuirkPolicy policy, IReadOnlyList<NativeCraftingQuirkRule> rules,
        IReadOnlySet<NativeCraftingReference>? recipeEligible = null,
        IReadOnlySet<NativeCraftingReference>? excluded = null,
        IReadOnlyDictionary<string, bool>? conditions = null, NativeCraftingPotencyResult? potency = null) =>
        ResolveCore(scope, product, NativeCraftingOutcomes.Checkless(), policy, rules,
            "destination-eligibility", "destination-unused-selection", "destination-unused-secondary",
            recipeEligible, excluded, conditions, potency: potency, establishAllowance: false, validationOnly: true);

    private static NativeCraftingQuirkResult ResolveCore(NativeCraftingScope scope,
        NativeCraftingProduct product, NativeCraftingOutcome outcome,
        NativeCraftingQuirkPolicy policy, IReadOnlyList<NativeCraftingQuirkRule> rules,
        string attemptId, string selectionInputKey, string secondaryInputKey,
        IReadOnlySet<NativeCraftingReference>? recipeEligible = null,
        IReadOnlySet<NativeCraftingReference>? excluded = null,
        IReadOnlyDictionary<string, bool>? conditions = null,
        NativeCraftingInputBinding? performer = null, NativeCraftingPotencyResult? potency = null,
        string? originalAllowanceReceiptId = null, bool establishAllowance = true, bool validationOnly = false)
    {
        NativeCraftingQuirkResult Fail(string reason) => new(NativeCraftingPlanStatus.Unresolved, reason, null, []);
        if (scope is null || product is null || policy is null || outcome is null ||
            !ValidProduct(product) || !NativeCraftingProvenance.Valid(product) ||
            !Id(policy.Id) || !Id(policy.ProcedureId) || !Id(policy.Pool) ||
            !Id(attemptId) || !Id(selectionInputKey) || !Id(secondaryInputKey) ||
            (scope.Recipe?.ProcedureId ?? scope.Invocation.Selection.ProcedureId) != policy.ProcedureId ||
            policy.AbsoluteQuirkLimit is < 0 or > 128 || policy.TotalBoonAllowance < 0 ||
            policy.TotalBoonAllowance > policy.AbsoluteQuirkLimit ||
            !Enum.IsDefined(policy.Exhaustion) || !Enum.IsDefined(policy.SelectionMode) ||
            outcome.Boons is < 0 or > 128 || outcome.Flaws is < 0 or > 128 ||
            outcome.Boons + outcome.Flaws > 128 ||
            (outcome.Catastrophic && (outcome.Boons != 0 || outcome.Flaws != 0)) ||
            (outcome.Margin is null && (outcome.Boons != 0 || outcome.Flaws != 0 || outcome.Catastrophic)) ||
            rules is null || rules.Count > 128 || rules.Any(r => !ValidRule(r)) ||
            rules.Select(r => r.Definition.Reference).Distinct().Count() != rules.Count ||
            (conditions is not null && (conditions.Count > 128 || conditions.Keys.Any(k => !Id(k)))))
            return Fail("invalid-quirk-resolution");

        if (policy.RequiresPotencyEvidence && potency is null)
            return Fail("essence-potency-evidence-required");
        if (potency is not null && !NativeCraftingPotency.ValidResult(potency))
            return Fail("invalid-or-ineligible-essence-potency");
        var boonLimit = Math.Min(policy.TotalBoonAllowance, potency?.TotalBoonAllowance ?? policy.TotalBoonAllowance);
        var productState = Hash(new { product.ProductId, product.Definition, product.Quantity, product.Kind,
            product.RecoverySourceId, Properties = product.Properties.OrderBy(p => p.PropertyId, StringComparer.Ordinal).ToArray(),
            Quirks = product.Quirks.OrderBy(q => q.OccurrenceId, StringComparer.Ordinal).ToArray(),
            product.ProductionReceipts, product.ApplicableAllowanceReceiptIds });
        var byReference = rules.ToDictionary(r => r.Definition.Reference);
        // Only a single, exact authored substitution is supported. A fallback
        // must stay within the source classification and every source pool.
        if (rules.Any(r => r.InapplicableFallback is { } target &&
            (!byReference.TryGetValue(target, out var replacement) || replacement.Kind != r.Kind ||
                replacement.InapplicableFallback is not null ||
                !r.Pools.All(p => replacement.Pools.Contains(p, StringComparer.Ordinal)))))
            return Fail("invalid-quirk-fallback");
        if ((recipeEligible is not null && recipeEligible.Any(r => !ValidReference(r) || !byReference.ContainsKey(r))) ||
            (excluded is not null && excluded.Any(r => !ValidReference(r) || !byReference.ContainsKey(r))))
            return Fail("invalid-quirk-pool-restriction");
        // Do not infer a previous quirk's classification from its name.
        if (product.Quirks.Any(q => !byReference.ContainsKey(q.Definition)))
            return Fail("existing-quirk-definition-unavailable");
        if (product.Quirks.Any(q => !OccurrenceMatchesRule(q, byReference[q.Definition])))
            return Fail("existing-quirk-effect-projection-mismatch");
        var resolutionHash = Hash(new { outcome, policy, productState, potency,
            Rules = Ordered(rules).Select(RuleHash).ToArray(),
            Eligible = recipeEligible is null ? null : OrderedReferences(recipeEligible),
            Excluded = OrderedReferences(excluded),
            Conditions = conditions?.OrderBy(p => p.Key, StringComparer.Ordinal).ToArray() });
        var historyHash = resolutionHash;
        var existing = product.Quirks.ToList();
        if (existing.GroupBy(q => StableId(q.Definition)).Any(g => g.Count() > 1 &&
            g.Any(q => !byReference[q.Definition].Repeatable)))
            return Fail("existing-nonrepeatable-quirk-duplicated");
        var scoped = existing.Where(q => q.OriginKind == policy.ProcedureId).ToArray();
        var boonCount = scoped.Count(q => byReference[q.Definition].Kind == NativeCraftingQuirkKind.Boon);
        var scopedCount = scoped.Length;
        if (boonCount > boonLimit || scopedCount > policy.AbsoluteQuirkLimit)
            return Fail("existing-quirk-limit-exceeded");
        if (validationOnly)
            return new(NativeCraftingPlanStatus.Resolved, "validated", product, []);
        if (outcome.Catastrophic)
            return new(NativeCraftingPlanStatus.Resolved, "catastrophic", null, [], true);

        var pending = new Queue<(NativeCraftingQuirkKind Kind, IReadOnlyList<(string, string)> Ancestors)>();
        var capped = false;
        void Enqueue(NativeCraftingQuirkKind kind, int count, IReadOnlyList<(string, string)> ancestors)
        {
            // Do not consume budget for an explicitly skipped selection.
            // Nested producers share the actual committed-in-plan boon count;
            // the independent queue/iteration limit bounds skipped requests.
            if (kind == NativeCraftingQuirkKind.Boon)
            {
                var remaining = Math.Max(0, boonLimit - boonCount);
                if (count > remaining) { capped = true; count = remaining; }
            }
            for (var i = 0; i < count; i++) pending.Enqueue((kind, ancestors));
        }
        Enqueue(NativeCraftingQuirkKind.Boon, outcome.Boons, []);
        Enqueue(NativeCraftingQuirkKind.Flaw, outcome.Flaws, []);
        var seenEvents = new HashSet<string>(StringComparer.Ordinal);
        var occupied = existing.Select(q => q.OccurrenceId).ToHashSet(StringComparer.Ordinal);
        var step = 0;
        var skipped = false;
        while (pending.TryDequeue(out var next))
        {
            if (++step > 256 || pending.Count > 256) return Fail("quirk-expansion-limit");
            if (next.Kind == NativeCraftingQuirkKind.Boon && boonCount >= boonLimit)
            {
                capped = true;
                continue;
            }
            if (scopedCount >= policy.AbsoluteQuirkLimit || existing.Count >= 128)
                return Fail("absolute-quirk-limit");

            var presentProperties = product.Properties.Concat(existing.SelectMany(q => q.Properties))
                .Select(p => p.Definition).ToHashSet();
            // Source rows carry the random weight; an explicit substitution
            // preserves that weight instead of treating it as a reroll.
            var candidates = new List<NativeCraftingQuirkRule>();
            var targets = new Dictionary<NativeCraftingReference, NativeCraftingQuirkRule>();

            bool PoolPermits(NativeCraftingQuirkRule rule) =>
                rule.Kind == next.Kind && rule.Pools.Contains(policy.Pool, StringComparer.Ordinal) &&
                (recipeEligible is null || recipeEligible.Contains(rule.Definition.Reference)) &&
                excluded?.Contains(rule.Definition.Reference) != true &&
                !existing.Any(q => StableId(q.Definition) == StableId(rule.Definition.Reference) &&
                    (!rule.Repeatable || !byReference[q.Definition].Repeatable));

            // false means a proven mismatch; null means missing required facts.
            bool? Applies(NativeCraftingQuirkRule rule) =>
                (rule.RequiredProperties is not null && !rule.RequiredProperties.All(presentProperties.Contains)) ||
                (rule.ForbiddenProperties is not null && rule.ForbiddenProperties.Any(presentProperties.Contains)) ||
                rule.RequiredConditions?.Any(c => conditions?.Any(f => f.Key == c && !f.Value) == true) == true
                    ? false : rule.RequiredConditions?.Any(c => conditions?.Any(f => f.Key == c) != true) == true
                        ? null : true;
            bool? PotencyPermits(NativeCraftingQuirkRule rule) =>
                rule.MinimumPotency is null && rule.MaximumPotency is null ? true :
                potency is null ? null :
                !((rule.MinimumPotency is int min && potency.Potency < min) ||
                    (rule.MaximumPotency is int max && potency.Potency > max));

            foreach (var rule in Ordered(rules))
            {
                if (!PoolPermits(rule)) continue;
                var applies = Applies(rule);
                var potencyPermits = PotencyPermits(rule);
                if (potencyPermits == false || (applies == false && rule.InapplicableFallback is null))
                    continue;
                if (applies is null) return Fail("quirk-condition-unresolved");
                if (potencyPermits is null) return Fail("quirk-potency-unresolved");
                var target = rule;
                if (applies == false && rule.InapplicableFallback is { } fallback)
                {
                    target = byReference[fallback];
                    // Substitution never waives explicit pool, recipe, potency,
                    // applicability or repeatability restrictions on the target.
                    if (!PoolPermits(target)) continue;
                    var targetApplies = Applies(target);
                    var targetPotency = PotencyPermits(target);
                    if (targetApplies == false || targetPotency == false) continue;
                    if (targetApplies is null) return Fail("quirk-condition-unresolved");
                    if (targetPotency is null) return Fail("quirk-potency-unresolved");
                }
                candidates.Add(rule);
                targets.Add(rule.Definition.Reference, target);
            }
            var eligibleTargets = targets.Values.DistinctBy(r => r.Definition.Reference).ToArray();
            if (candidates.Select(r => StableId(r.Definition.Reference)).Distinct().Count() != candidates.Count ||
                eligibleTargets.Select(r => StableId(r.Definition.Reference)).Distinct().Count() != eligibleTargets.Length)
                return Fail("ambiguous-quirk-revision");
            if (candidates.Count == 0)
            {
                if (policy.Exhaustion == NativeCraftingQuirkExhaustion.Skip) { skipped = true; continue; }
                return Fail("quirk-pool-exhausted");
            }

            var selectionOccurrence = "quirk-" + Hash(new { product.ProductId, scope.OperationId, scope.Invocation.Id, attemptId, step });
            var options = Ordered(eligibleTargets).Select(r => r.Definition.Reference).ToArray();
            var tickets = candidates.Sum(r => r.Weight);
            var binding = Bind(new { policy.Id, policy.ProcedureId, policy.Pool, boonLimit, policy.AbsoluteQuirkLimit, product.ProductId,
                attemptId, step, kind = next.Kind.ToString(), mode = policy.SelectionMode.ToString(),
                poolHash = Hash(candidates.Select(r => new { r.Definition.Reference, r.Weight,
                    Target = targets[r.Definition.Reference].Definition.Reference }).ToArray()),
                tickets, boonCount, scopedCount, historyHash,
                ancestry = next.Ancestors.Select(a => new { Source = a.Item1, Definition = a.Item2 }).ToArray() });
            var input = scope.GetInput(selectionInputKey, selectionOccurrence, binding);
            if (input is null)
                return Missing(selectionInputKey, selectionOccurrence, binding, policy.SelectionMode,
                    policy.SelectionMode == NativeCraftingQuirkSelectionMode.AuthorizedChoice
                        ? options.Select(r => ChoiceId(r)).ToArray() : null);
            if (!Accept(input, policy.SelectionMode)) return Fail("invalid-quirk-selection-evidence");
            NativeCraftingQuirkRule? selected = null;
            if (policy.SelectionMode == NativeCraftingQuirkSelectionMode.WeightedEvent &&
                input.Value.ValueKind == JsonValueKind.Number && input.Value.TryGetInt32(out var ticket))
            {
                var row = WeightedAt(candidates, ticket);
                if (row is not null) selected = targets[row.Definition.Reference];
            }
            else if (policy.SelectionMode == NativeCraftingQuirkSelectionMode.AuthorizedChoice &&
                input.Value.ValueKind == JsonValueKind.String)
                selected = eligibleTargets.SingleOrDefault(r => ChoiceId(r.Definition.Reference) == input.Value.GetString());
            if (selected is null) return Fail("invalid-quirk-selection");
            var selectedIdentity = StableId(selected.Definition.Reference);
            if (next.Ancestors.Contains(selectedIdentity)) return Fail("circular-quirk-expansion");

            var occurrenceId = "quirk-" + Hash(new { product.ProductId, scope.OperationId, scope.Invocation.Id,
                attemptId, step, Event = input.EventId ?? input.EvidenceId });
            if (!occupied.Add(occurrenceId)) return Fail("duplicate-quirk-occurrence");
            JsonElement? secondary = null;
            NativeCraftingVerifiedInput? secondaryEvidence = null;
            if (selected.SecondaryOptions is { } secondaryOptions)
            {
                var secondaryOccurrence = selectionOccurrence + "-choice";
                var secondaryBinding = Bind(new { policy.Id, product.ProductId, attemptId, step,
                    quirk = selected.Definition.Reference, effect = selected.SecondaryEffect,
                    mode = selected.SecondaryMode.ToString(), options = secondaryOptions,
                    historyHash, selectionEvent = input.EventId ?? input.EvidenceId, selection = input.Value });
                var evidence = scope.GetInput(secondaryInputKey, secondaryOccurrence, secondaryBinding);
                if (evidence is null)
                    return Missing(secondaryInputKey, secondaryOccurrence, secondaryBinding, selected.SecondaryMode,
                        selected.SecondaryMode == NativeCraftingQuirkSelectionMode.AuthorizedChoice ? secondaryOptions : null);
                if (!Accept(evidence, selected.SecondaryMode)) return Fail("invalid-secondary-evidence");
                string? choice = null;
                if (selected.SecondaryMode == NativeCraftingQuirkSelectionMode.AuthorizedChoice &&
                    evidence.Value.ValueKind == JsonValueKind.String)
                    choice = evidence.Value.GetString();
                else if (selected.SecondaryMode == NativeCraftingQuirkSelectionMode.WeightedEvent &&
                    evidence.Value.ValueKind == JsonValueKind.Number && evidence.Value.TryGetInt32(out var index) &&
                    index >= 1 && index <= secondaryOptions.Count)
                    choice = secondaryOptions[index - 1];
                if (choice is null || !secondaryOptions.Contains(choice, StringComparer.Ordinal))
                    return Fail("invalid-secondary-choice");
                secondary = JsonSerializer.SerializeToElement(choice);
                secondaryEvidence = evidence;
            }
            var properties = selected.Definition.EffectDefinitions.Select((effect, i) =>
                new NativeCraftingProperty(occurrenceId + "-" + i, effect, occurrenceId,
                    effect == selected.SecondaryEffect ? secondary : null)).ToArray();
            existing.Add(new(occurrenceId, selected.Definition.Reference, policy.ProcedureId,
                scope.Invocation.Id, properties));
            historyHash = Hash(new { previous = historyHash, occurrenceId, selected = selected.Definition.Reference,
                selectionEvent = input.EventId ?? input.EvidenceId, selection = input.Value,
                secondaryEvent = secondaryEvidence?.EventId ?? secondaryEvidence?.EvidenceId, secondary });
            scopedCount++;
            if (next.Kind == NativeCraftingQuirkKind.Boon) boonCount++;
            var ancestry = next.Ancestors.Append(selectedIdentity).ToArray();
            Enqueue(NativeCraftingQuirkKind.Boon, selected.AdditionalBoons, ancestry);
            Enqueue(NativeCraftingQuirkKind.Flaw, selected.AdditionalFlaws, ancestry);
        }
        // Selection eligibility must still hold on the completed generated
        // projection. Later choices cannot invalidate an earlier newly
        // generated occurrence. Do not reapply historical selection gates to
        // unrelated existing effects, and never reroll an invalid projection.
        var finalProjection = product with { Quirks = existing.ToArray() };
        var originalIds = product.Quirks.Select(occurrence => occurrence.OccurrenceId).ToHashSet(StringComparer.Ordinal);
        if (existing.Any(occurrence => !originalIds.Contains(occurrence.OccurrenceId) &&
            !NativeCraftingDestinationEligibility.QuirkPropertiesEligible(
                byReference[occurrence.Definition], occurrence, finalProjection)))
            return Fail("generated-quirk-final-property-ineligible");
        var projected = NativeCraftingProvenance.Record(scope, product, existing, policy, attemptId,
            potency, boonLimit, originalAllowanceReceiptId, establishAllowance);
        if (projected is null) return Fail("production-provenance-unresolved");
        return new(NativeCraftingPlanStatus.Resolved,
            skipped ? "explicit-pool-exhaustion-skip" : capped ? "boon-allowance-reached" : "resolved",
            projected, []);

        NativeCraftingInputBinding Bind<T>(T mechanical) =>
            new(performer?.ParticipantRole, performer?.CharacterId, performer?.ContributionKey,
                new NativeCraftingInputContext(performer?.Context?.RequirementId,
                    performer?.Context?.RequirementOccurrenceId, performer?.Context?.PhaseKey,
                    JsonSerializer.SerializeToElement(new { mechanical, performerContext = performer?.Context?.MechanicalContext,
                        source = scope.Recipe?.Reference, product = product.Definition, productState, potency, resolutionHash })));

        bool Accept(NativeCraftingVerifiedInput evidence, NativeCraftingQuirkSelectionMode mode) =>
            evidence.Origin == (mode == NativeCraftingQuirkSelectionMode.WeightedEvent
                ? NativeCraftingInputOrigin.VerifiedEvent : NativeCraftingInputOrigin.VerifiedChoice) &&
            Id(evidence.EventId ?? evidence.EvidenceId) &&
            seenEvents.Add(evidence.EventId ?? evidence.EvidenceId);

        NativeCraftingQuirkResult Missing(string key, string occurrence, NativeCraftingInputBinding binding,
            NativeCraftingQuirkSelectionMode mode, IReadOnlyList<string>? offered)
        {
            if (scope.IsInputOccurrenceCommitted(key, occurrence) ||
                scope.InputOccurrences(key).Any(i => i.OccurrenceId == occurrence))
                return Fail("invalid-or-committed-quirk-input");
            return new(NativeCraftingPlanStatus.NeedsInput, "quirk-input-required", null,
                [new(key, mode == NativeCraftingQuirkSelectionMode.WeightedEvent ? "roll" : "choice",
                    Options: offered, OccurrenceId: occurrence, Binding: binding)]);
        }
    }

    public static string ChoiceId(NativeCraftingReference reference) => "choice-" + Hash(reference);
}
