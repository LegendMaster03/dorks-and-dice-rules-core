using System.Collections.ObjectModel;
using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>A compiled procedure's parameter policy. Structured values require a
/// compiled shape validator. Authored content supplies data, never delegates.</summary>
public sealed record NativeCraftingParameterRule(
    string Key, JsonValueKind Kind, bool Required = false,
    JsonElement? DefaultValue = null, bool AllowOverride = false,
    Func<JsonElement, bool>? Validate = null);

public sealed record NativeCraftingParameterResult(
    bool Resolved, IReadOnlyDictionary<string, JsonElement> Values,
    IReadOnlyList<string> Issues);

/// <summary>Opt-in typed parameter resolution for a procedure. Does not decide
/// eligibility, execution mode, or authorization. Call from both planning and
/// resolution with the same compiled schema.</summary>
public static class NativeCraftingRecipeParameters
{
    public static NativeCraftingParameterResult Resolve(NativeCraftingScope scope,
        IReadOnlyList<NativeCraftingParameterRule> schema) =>
        Resolve(scope.Recipe?.Parameters, scope.Configuration, schema);

    public static NativeCraftingParameterResult Resolve(
        IReadOnlyDictionary<string, JsonElement>? authored,
        IReadOnlyDictionary<string, JsonElement>? configuration,
        IReadOnlyList<NativeCraftingParameterRule> schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        NativeCraftingParameterResult Fail(string issue) =>
            new(false, new ReadOnlyDictionary<string, JsonElement>(
                new Dictionary<string, JsonElement>(StringComparer.Ordinal)), [issue]);

        if (schema.Count > 128 || authored?.Count > 128 || configuration?.Count > 128)
            return Fail("recipe-parameter-limit");
        var rules = new Dictionary<string, NativeCraftingParameterRule>(StringComparer.Ordinal);
        foreach (var rule in schema)
        {
            if (rule is null || !ValidKey(rule.Key) ||
                rule.Kind is not (JsonValueKind.String or JsonValueKind.Number or
                    JsonValueKind.True or JsonValueKind.False or JsonValueKind.Object or JsonValueKind.Array) ||
                (rule.Kind is JsonValueKind.Object or JsonValueKind.Array && rule.Validate is null) ||
                !rules.TryAdd(rule.Key, rule))
                return Fail("invalid-recipe-parameter-schema");
            if (rule.DefaultValue is { } value && !ValidValue(rule, value))
                return Fail("invalid-recipe-parameter-default:" + rule.Key);
        }
        if (authored is not null)
            foreach (var pair in authored)
                if (!rules.TryGetValue(pair.Key, out var rule) || !ValidValue(rule, pair.Value))
                    return Fail("invalid-authored-recipe-parameter:" + pair.Key);
        if (configuration is not null)
            foreach (var pair in configuration)
            {
                if (!rules.TryGetValue(pair.Key, out var rule) || !ValidValue(rule, pair.Value))
                    return Fail("invalid-recipe-configuration:" + pair.Key);
                if (!rule.AllowOverride)
                    return Fail("recipe-parameter-override-not-permitted:" + pair.Key);
            }

        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var rule in schema)
        {
            JsonElement? value = rule.DefaultValue;
            if (authored?.TryGetValue(rule.Key, out var authoredValue) == true)
                value = authoredValue;
            if (configuration?.TryGetValue(rule.Key, out var configuredValue) == true)
                value = configuredValue;
            if (value is { } selected)
                values.Add(rule.Key, selected.Clone());
            else if (rule.Required)
                return Fail("required-recipe-parameter-missing:" + rule.Key);
        }
        return new(true, new ReadOnlyDictionary<string, JsonElement>(values), []);
    }

    private static bool ValidKey(string? key) =>
        !string.IsNullOrWhiteSpace(key) && key.Length <= 160;

    private static bool ValidValue(NativeCraftingParameterRule rule, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Undefined)
            return false;
        var boolean = rule.Kind is JsonValueKind.True or JsonValueKind.False;
        if (boolean ? value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)
            : value.ValueKind != rule.Kind)
            return false;
        if (value.GetRawText().Length > 65536 || !UniqueProperties(value, 0))
            return false;
        return rule.Validate?.Invoke(value) != false;
    }

    // Reject duplicate JSON property names rather than allowing last-value wins.
    private static bool UniqueProperties(JsonElement value, int depth)
    {
        if (depth > 32) return false;
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in value.EnumerateObject())
                if (!names.Add(property.Name) || !UniqueProperties(property.Value, depth + 1))
                    return false;
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (var item in value.EnumerateArray())
                if (!UniqueProperties(item, depth + 1)) return false;
        return true;
    }
}
