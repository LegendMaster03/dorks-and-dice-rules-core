using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>
/// Evaluates the reviewed numeric subset of native condition effects. It does not
/// silently interpret text, source-specific predicates, or arbitrary roll grants.
/// The caller must retain the returned issues alongside any resolved values.
/// </summary>
public sealed record NativeConditionCalculation(NativeNumeric Result, IReadOnlyList<NativeIssue> Issues);

/// <summary>
/// A roll is evaluated from the affected creature's point of view. Attack roles
/// are explicit so attacks BY and AGAINST the creature are never conflated.
/// </summary>
public sealed record NativeRollContext(string AppliesTo, string Subject, string? Ability = null);

/// <summary>
/// Explicit facts about one roll or attack. Absent facts mean unknown, not false.
/// Native predicate keys are whitelisted and never evaluated as arbitrary expressions.
/// </summary>
public sealed record NativeEffectContext(
    IReadOnlyDictionary<string, bool>? Flags = null,
    IReadOnlyDictionary<string, string>? Qualifiers = null,
    IReadOnlyList<string>? SourceDamageTypes = null);

public sealed record NativeConditionRollMode(string Status, NativeRollMode? Mode,
    IReadOnlyList<NativeIssue> Issues);

public static partial class NativeConditionEffects
{
    public static NativeConditionRollMode RollMode(NativeCatalogSnapshot catalog,
        IReadOnlyList<string> conditionIds, NativeRollContext context,
        NativeEffectContext? facts = null) =>
        RollModeWithVerifiedGrants(catalog, conditionIds, context, facts, false, false);

    // Read-only roll-mode preview. A caller declaration does not authorize a combat roll.
    public static NativeConditionRollMode RollMode(NativeCatalogSnapshot catalog,
        IReadOnlyList<string> conditionIds, NativeRollContext context,
        NativeEffectContext? facts, bool declaredDisadvantage) =>
        RollModeWithVerifiedGrants(catalog, conditionIds, context, facts, false, declaredDisadvantage);

    // Non-condition roll-mode grants are verified by their owning procedure.
    // Combine the actual flags, not a previously collapsed effective mode:
    // advantage and disadvantage can already have cancelled one another.
    internal static NativeConditionRollMode RollModeWithVerifiedGrants(
        NativeCatalogSnapshot catalog, IReadOnlyList<string> conditionIds,
        NativeRollContext context, NativeEffectContext? facts,
        bool advantageGranted, bool disadvantageGranted) =>
        RollModeWithVerifiedGrants(catalog, conditionIds, context, facts,
            advantageGranted, disadvantageGranted, out _, out _);

    // Preserve the underlying flags for callers combining distinct roll roles.
    // A Normal effective result can represent either no grants or cancellation.
    internal static NativeConditionRollMode RollModeWithVerifiedGrants(
        NativeCatalogSnapshot catalog, IReadOnlyList<string> conditionIds,
        NativeRollContext context, NativeEffectContext? facts,
        bool advantageGranted, bool disadvantageGranted,
        out bool advantage, out bool disadvantage)
    {
        advantage = advantageGranted;
        disadvantage = disadvantageGranted;
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(conditionIds);
        ArgumentNullException.ThrowIfNull(context);
        var issues = new List<NativeIssue>();
        if (context.AppliesTo is not ("attack-roll" or "ability-check" or "saving-throw") ||
            context.Subject is not ("affected-creature" or "attacks-by-affected-creature" or
                "attacks-against-affected-creature" or "charmer"))
        {
            issues.Add(new("roll-context-invalid", "roll", "Roll type and subject must be explicit."));
            return new("invalid-input", null, issues);
        }
        foreach (var (id, effect) in Effects(catalog, conditionIds, issues))
        {
            if (ReadString(effect, "type") != "roll-mode" ||
                ReadString(effect, "appliesTo") != context.AppliesTo) continue;
            var subject = ReadString(effect, "subject");
            if (subject is not null)
            {
                if (subject != context.Subject) continue;
            }
            else if (context.Subject != "affected-creature" &&
                     !(context.AppliesTo == "attack-roll" &&
                       context.Subject == "attacks-by-affected-creature"))
            {
                continue;
            }
            var ability = ReadString(effect, "ability");
            if (ability is not null && string.IsNullOrWhiteSpace(context.Ability))
            {
                issues.Add(new("roll-ability-required", id,
                    "The native roll effect requires an explicit saving throw or check ability."));
                continue;
            }
            if (ability is not null && ability != context.Ability) continue;
            var match = Predicate(effect, facts);
            if (match is null)
            {
                issues.Add(new("conditional-roll-unresolved", id,
                    "The roll predicate is unsupported or its required event facts are missing."));
                continue;
            }
            if (match == false) continue;
            switch (ReadString(effect, "mode"))
            {
                case "advantage": advantage = true; break;
                case "disadvantage": disadvantage = true; break;
                default:
                    issues.Add(new("roll-mode-unsupported", id,
                        "Unknown native roll modifier."));
                    break;
            }
        }
        if (issues.Count > 0)
            return new("unsupported", null, issues);
        return new("resolved", advantage == disadvantage ? NativeRollMode.Normal :
            advantage ? NativeRollMode.Advantage : NativeRollMode.Disadvantage, issues);
    }

    // Read-only numeric attack effects, separate from the existing roll-mode
    // reducer. Unknown contextual effects remain unresolved rather than zero.
    internal static NativeConditionCalculation OrdinaryAttackAdjustment(NativeCatalogSnapshot catalog,
        IReadOnlyList<string> conditionIds)
    {
        var issues = new List<NativeIssue>();
        var groups = new HashSet<string>(StringComparer.Ordinal);
        long total = 0;
        foreach (var (id, effect) in Effects(catalog, conditionIds, issues))
        {
            if (ReadString(effect, "type") != "roll-modifier" ||
                ReadString(effect, "appliesTo") != "attack-roll") continue;
            var group = ReadString(effect, "nonStackingGroup");
            if (ReadString(effect, "operation") != "add" ||
                effect.TryGetProperty("subject", out _) ||
                effect.TryGetProperty("ability", out _) ||
                !effect.TryGetProperty("value", out var value) ||
                value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var amount) ||
                (group is not null && !groups.Add(group)))
            {
                issues.Add(new("attack-numeric-effect-unresolved", id,
                    "An attack modifier needs additional composition or context."));
                continue;
            }
            var applies = Predicate(effect, null);
            if (applies is null)
                issues.Add(new("attack-numeric-effect-unresolved", id, "Attack modifier requires contextual facts."));
            else if (applies == true) total += amount;
        }
        if (issues.Count != 0 || total is < int.MinValue or > int.MaxValue)
            return new(new("unsupported", null, "Condition attack modifier unresolved."), issues);
        return new(new("resolved", (int)total), issues);
    }

    public static NativeConditionCalculation ArmorClass(NativeCatalogSnapshot catalog,
        IReadOnlyList<string> conditionIds, NativeDefenseProfile profile,
        IReadOnlyDictionary<string, int> contributions, NativeEffectContext? facts = null) =>
        ArmorClassWithSizeAdjustment(catalog, conditionIds, profile, contributions, facts, null);

    // The verified attack supplies opponent-relative Size only for the profile
    // delta; the original intrinsic contribution remains the Base AC input.
    internal static NativeConditionCalculation ArmorClassWithSizeAdjustment(NativeCatalogSnapshot catalog,
        IReadOnlyList<string> conditionIds, NativeDefenseProfile profile,
        IReadOnlyDictionary<string, int> contributions, NativeEffectContext? facts, int? relativeSize)
    {
        var issues = new List<NativeIssue>();
        var effective = new Dictionary<string, int>(contributions, StringComparer.Ordinal);
        var positiveDexterityDenied = false;
        var dodgeDenied = false;
        int? replacementDexterity = null;
        if (relativeSize is int size) effective["size"] = size;
        var additive = new List<int>();
        var groups = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (id, effect) in Effects(catalog, conditionIds, issues))
        {
            if (ReadString(effect, "type") != "defense-adjustment") continue;
            var match = Predicate(effect, facts);
            if (match is null)
            {
                issues.Add(new("conditional-defense-unresolved", id,
                    "The defense predicate is unsupported or its required event facts are missing."));
                continue;
            }
            if (match == false) continue;
            switch (ReadString(effect, "operation"))
            {
                case "suppress-contributions":
                    if (!effect.TryGetProperty("contributions", out var suppressed) ||
                        suppressed.ValueKind != JsonValueKind.Array)
                    {
                        issues.Add(new("defense-effect-unsupported", id, "Invalid contribution list."));
                        break;
                    }
                    foreach (var member in suppressed.EnumerateArray())
                    {
                        var part = member.ValueKind == JsonValueKind.String ? member.GetString() : null;
                        switch (part)
                        {
                            case "positive-dexterity":
                                positiveDexterityDenied = true;
                                effective["dexterity"] = Math.Min(0, effective.GetValueOrDefault("dexterity"));
                                break;
                            case "dodge":
                                dodgeDenied = true;
                                effective["dodge"] = 0;
                                break;
                            default:
                                issues.Add(new("defense-effect-unsupported", id,
                                    "Unrecognized AC contribution suppression."));
                                break;
                        }
                    }
                    break;
                case "set-effective-ability-score" when
                    ReadString(effect, "defense") == "armor-class" &&
                    ReadString(effect, "ability") == "dexterity" &&
                    ReadInt(effect, "value") is int score && score == 0 &&
                    ReadInt(effect, "modifier") is int modifierFromScore &&
                    modifierFromScore == NativeStatisticArithmetic.AbilityModifier(score) &&
                    HasExactStrings(effect, "supersedes", ["positive-dexterity", "dodge"]) &&
                    HasExactStrings(effect, "appliesTo", ["normal", "touch", "flat-footed", "touch-flat-footed"]):
                    if (replacementDexterity is int prior && prior != modifierFromScore)
                        issues.Add(new("defense-stacking-unresolved", id,
                            "Distinct effective Dexterity replacements require a stacking decision."));
                    else
                        replacementDexterity = modifierFromScore;
                    positiveDexterityDenied = true;
                    dodgeDenied = true;
                    effective["dodge"] = 0;
                    break;
                case "add-modifier" when ReadString(effect, "defense") == "armor-class" &&
                    ReadInt(effect, "value") is int modifier:
                    var group = ReadString(effect, "nonStackingGroup");
                    if (group is null) additive.Add(modifier);
                    else if (!groups.TryGetValue(group, out var existing) ||
                             Math.Abs(modifier) > Math.Abs(existing)) groups[group] = modifier;
                    break;
                default:
                    issues.Add(new("defense-effect-unsupported", id,
                        "No implemented native arithmetic for this defense effect."));
                    break;
            }
        }
        // Apply the replacement once after scanning suppression effects. It
        // supersedes the Dexterity contribution, not the actor's saved score.
        if (replacementDexterity.HasValue) effective["dexterity"] = replacementDexterity.Value;
        if (additive.Count > 1)
            issues.Add(new("defense-stacking-unresolved", "armor-class",
                "Multiple ungrouped condition modifiers need a stacking decision."));
        if (issues.Count != 0)
            return new(new("unsupported", null, "Condition defense calculation is incomplete."), issues);
        var baseValue = NativeDefenses.EvaluateBase(contributions);
        // Any effective Base AC contribution change belongs in the signed
        // profile delta, not the stored attack-independent Base AC.
        var intrinsicDelta = checked(NativeDefenses.EvaluateBase(effective) - baseValue);
        var effectiveProfile = positiveDexterityDenied && dodgeDenied
            ? NativeDefenses.WithoutActiveAvoidance(profile) : profile;
        var profileModifier = checked(intrinsicDelta +
            NativeDefenses.EvaluateModifier(effectiveProfile, effective) + additive.Sum() + groups.Values.Sum());
        return new(new("resolved", checked(baseValue + profileModifier)), issues);
    }

    private static bool HasExactStrings(JsonElement effect, string key, string[] expected) =>
        effect.TryGetProperty(key, out var property) && property.ValueKind == JsonValueKind.Array &&
        property.GetArrayLength() == expected.Length &&
        property.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String) &&
        expected.ToHashSet(StringComparer.Ordinal).SetEquals(property.EnumerateArray().Select(x => x.GetString()!));

    public static NativeConditionCalculation WalkSpeed(NativeCatalogSnapshot catalog,
        IReadOnlyList<string> conditionIds, int baseSpeed,
        NativeEffectContext? facts = null)
    {
        var issues = new List<NativeIssue>();
        if (baseSpeed < 0) return new(new("invalid-input", null, "Base speed can not be negative."),
            [new("invalid-speed", "movement.walk", "Negative speed.")]);
        var value = (decimal)baseSpeed;
        var forcedZero = false;
        foreach (var (id, effect) in Effects(catalog, conditionIds, issues))
        {
            if (ReadString(effect, "type") != "speed") continue;
            var match = Predicate(effect, facts);
            if (match is null)
            {
                issues.Add(new("conditional-speed-unresolved", id,
                    "The speed predicate is unsupported or its required event facts are missing."));
                continue;
            }
            if (match == false) continue;
            switch (ReadString(effect, "operation"))
            {
                case "set" when ReadInt(effect, "value") == 0:
                    forcedZero = true;
                    value = 0;
                    break;
                case "multiply" when effect.TryGetProperty("factor", out var factor) &&
                     factor.ValueKind == JsonValueKind.Number && factor.TryGetDecimal(out var multiplier) &&
                     multiplier >= 0 && multiplier <= 1:
                    if (!forcedZero) value *= multiplier;
                    break;
                default:
                    issues.Add(new("speed-effect-unsupported", id,
                        "Speed operation is not executable from native typed data."));
                    break;
            }
        }
        if (issues.Count != 0 || value > int.MaxValue)
            return new(new("unsupported", null, "Speed modifiers remain unresolved."), issues);
        return new(value % 1 == 0 ? new("resolved", (int)value) :
            new("resolved", ExactValue: value), issues);
    }

    /// <summary>
    /// Three-valued predicate evaluation: true applies, false excludes, null is
    /// unknown or unsupported. Every key in a conjunction must be understood;
    /// an unrecognized key can never accidentally turn a conditional effect on.
    /// </summary>
    private static bool? Predicate(JsonElement effect, NativeEffectContext? facts)
    {
        if (!effect.TryGetProperty("when", out var when)) return true;
        if (when.ValueKind != JsonValueKind.Object) return null;
        var matched = true;
        foreach (var clause in when.EnumerateObject())
        {
            bool? result;
            switch (clause.Name)
            {
                case "fearSourceWithinLineOfSight":
                case "anchored":
                case "attackerCanSeeAffectedCreature":
                case "targetCanSeeAffectedCreature":
                    result = clause.Value.ValueKind is JsonValueKind.True or JsonValueKind.False &&
                        facts?.Flags?.TryGetValue(clause.Name, out var actualFlag) == true
                        ? actualFlag == clause.Value.GetBoolean() : null;
                    break;
                case "purpose":
                case "incomingAttackType":
                case "attackerRelationToGrappler":
                case "attackerRelationToPinner":
                case "targetRelationToGrappler":
                    result = clause.Value.ValueKind == JsonValueKind.String &&
                        facts?.Qualifiers?.TryGetValue(clause.Name, out var actualText) == true
                        ? string.Equals(actualText, clause.Value.GetString(), StringComparison.Ordinal)
                        : null;
                    break;
                case "sourceKind":
                    result = clause.Value.ValueKind == JsonValueKind.Array &&
                        facts?.Qualifiers?.TryGetValue("sourceKind", out var sourceKind) == true &&
                        clause.Value.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String)
                        ? clause.Value.EnumerateArray().Any(x => x.GetString() == sourceKind) : null;
                    break;
                case "sourceDealsDamageType":
                    result = clause.Value.ValueKind == JsonValueKind.String &&
                        facts?.SourceDamageTypes is not null
                        ? facts.SourceDamageTypes.Contains(clause.Value.GetString()!, StringComparer.Ordinal)
                        : null;
                    break;
                case "sourceDealsAnyDamageType":
                    result = clause.Value.ValueKind == JsonValueKind.Array &&
                        facts?.SourceDamageTypes is not null &&
                        clause.Value.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String)
                        ? clause.Value.EnumerateArray().Any(x =>
                            facts.SourceDamageTypes.Contains(x.GetString()!, StringComparer.Ordinal))
                        : null;
                    break;
                default:
                    result = null;
                    break;
            }
            if (result is null) return null;
            if (result == false) matched = false;
        }
        return matched;
    }

    // Resolve one unconditional, bounded condition delta for the authored
    // Strength/Dexterity cases. Constitution needs a separate HP transition
    // policy; distinct overlapping effects still need a stacking policy.
    internal sealed record AbilityScoreAdjustment(int Amount, int Minimum)
    {
        internal int? Apply(int basis)
        {
            var score = Math.Max(Minimum, basis + Amount);
            return score is >= 0 and <= 1000 ? score : null;
        }
    }

    internal static IReadOnlyDictionary<string, AbilityScoreAdjustment> AbilityScoreAdjustments(
        NativeCatalogSnapshot catalog, IReadOnlyList<string> conditionIds)
    {
        return Effects(catalog, conditionIds, [])
            .Select(pair => pair.Effect)
            .Where(effect => ReadString(effect, "type") == "effective-ability-score")
            .GroupBy(effect => ReadString(effect, "ability"))
            .Where(group => group.Key is "strength" or "dexterity")
            .Where(group => group.Count() == 1)
            .Select(group => (Ability: group.Key!, Effect: group.Single()))
            .Where(pair => ReadString(pair.Effect, "operation") == "add" &&
                !pair.Effect.TryGetProperty("when", out _) &&
                pair.Effect.TryGetProperty("affectsDerivedStatistics", out var derived) &&
                derived.ValueKind == JsonValueKind.True &&
                ReadInt(pair.Effect, "value") is >= -1000 and <= 1000 &&
                ReadInt(pair.Effect, "minimum") is >= 0 and <= 1000)
            .ToDictionary(pair => pair.Ability,
                pair => new AbilityScoreAdjustment(ReadInt(pair.Effect, "value")!.Value,
                    ReadInt(pair.Effect, "minimum")!.Value), StringComparer.Ordinal);
    }

    /// <summary>
    /// Keep unrelated character numbers when a condition only changes roll mode.
    /// Numeric condition effects not yet evaluated must invalidate their dependent
    /// values rather than advertise unmodified totals as effective values.
    /// </summary>
    public static void WithholdUnsupportedCharacterValues(NativeCatalogSnapshot catalog,
        IReadOnlyList<string> conditionIds, IDictionary<string, NativeNumeric> values,
        List<NativeIssue> issues, IReadOnlySet<string>? appliedAbilityEffects = null)
    {
        var conditionIssues = new List<NativeIssue>();
        var abilities = new HashSet<string>(StringComparer.Ordinal);
        var saves = false;
        var training = false;
        var initiative = false;
        foreach (var (id, effect) in Effects(catalog, conditionIds, conditionIssues))
        {
            var type = ReadString(effect, "type");
            if (type == "effective-ability-score")
            {
                var ability = ReadString(effect, "ability");
                if (ability is null) conditionIssues.Add(new(
                    "condition-ability-unresolved", id, "Condition ability target is missing."));
                else if (appliedAbilityEffects?.Contains(ability) != true) abilities.Add(ability);
            }
            if (type == "saving-throw" ||
                type == "roll-modifier" && ReadString(effect, "appliesTo") == "saving-throw")
                saves = true;
            if (type == "initiative" || type == "roll-modifier" && ReadString(effect, "appliesTo") == "initiative")
                initiative = true;
            if (type == "check" || type == "roll-modifier" &&
                ReadString(effect, "appliesTo") is "skill-check" or "ability-check")
                training = true;
        }
        var unknown = conditionIssues.Count != 0;
        issues.AddRange(conditionIssues);
        foreach (var key in values.Keys.ToArray())
        {
            var abilityDependent = abilities.Any(ability =>
                key.StartsWith("ability." + ability + ".", StringComparison.Ordinal) ||
                key == "save." + ability || key == "initiative" && ability == "dexterity" ||
                key == "hit-points.maximum" && ability == "constitution" ||
                key == "save.fortitude" && ability == "constitution" ||
                key == "save.reflex" && ability == "dexterity" ||
                key == "save.will" && ability == "wisdom" ||
                key.StartsWith("ac.", StringComparison.Ordinal) && key != "ac.base" && ability == "dexterity");
            var trainingValue = key.EndsWith(".total", StringComparison.Ordinal);
            var unsupported = abilityDependent || (initiative && key == "initiative") ||
                (saves && key.StartsWith("save.", StringComparison.Ordinal)) ||
                trainingValue && (training || abilities.Count > 0) ||
                unknown && key != "proficiency.bonus";
            if (!unsupported) continue;
            values[key] = new("unsupported", null,
                "A native condition has an unresolved numeric effect on this value.");
            issues.Add(new("condition-numeric-effect-unresolved", key,
                "The active condition needs additional numeric effect evaluation."));
        }
    }

    private static IEnumerable<(string Id, JsonElement Effect)> Effects(NativeCatalogSnapshot catalog,
        IReadOnlyList<string> conditionIds, List<NativeIssue> issues)
    {
        foreach (var id in conditionIds.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(id) || !catalog.TryGetById(id, out var condition) ||
                condition is null || condition.Category is not ("condition" or "leveled-condition"))
            {
                issues.Add(new("condition-unavailable", id ?? "", "Condition is not a native identity."));
                continue;
            }
            if (condition.Category == "leveled-condition")
            {
                issues.Add(new("condition-level-required", id, "Leveled condition needs an explicit level."));
                continue;
            }
            if (!condition.Definition.TryGetProperty("effects", out var effects) ||
                effects.ValueKind != JsonValueKind.Array)
            {
                issues.Add(new("condition-effects-unavailable", id,
                    "No typed condition effect collection."));
                continue;
            }
            foreach (var effect in effects.EnumerateArray())
            {
                if (effect.ValueKind == JsonValueKind.Object) yield return (id, effect);
                else issues.Add(new("condition-effect-invalid", id, "Effect must be an object."));
            }
        }
    }

    private static string? ReadString(JsonElement obj, string key) =>
        obj.TryGetProperty(key, out var element) && element.ValueKind == JsonValueKind.String
            ? element.GetString() : null;

    private static int? ReadInt(JsonElement obj, string key) =>
        obj.TryGetProperty(key, out var element) && element.ValueKind == JsonValueKind.Number &&
        element.TryGetInt32(out var value) ? value : null;
}
