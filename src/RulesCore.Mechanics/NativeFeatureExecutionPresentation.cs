using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Project authored integration limitations without inferring them
/// from descriptive rules text or granting mechanical execution permission.</summary>
internal static class NativeFeatureExecutionPresentation
{
    internal static IReadOnlyList<NativeFeatureExecutionDependency>? Read(JsonElement definition)
    {
        IReadOnlyList<NativeFeatureExecutionDependency> Invalid() =>
            [new("execution-metadata-unavailable", "Native execution dependency metadata could not be resolved.")];
        if (definition.ValueKind != JsonValueKind.Object) return Invalid();
        var root = definition.TryGetProperty("executionDependencies", out var rootValue);
        JsonElement nestedValue = default;
        var nested = definition.TryGetProperty("definition", out var body) &&
            body.ValueKind == JsonValueKind.Object && body.TryGetProperty("executionDependencies", out nestedValue);
        if (!root && !nested) return null;
        if (root && nested) return Invalid();
        var value = root ? rootValue : nestedValue;
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() is < 1 or > 32)
            return Invalid();
        var dependencies = new List<NativeFeatureExecutionDependency>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in value.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object || entry.EnumerateObject().Count() != 2 ||
                !entry.TryGetProperty("key", out var k) || k.ValueKind != JsonValueKind.String ||
                k.GetString() is not { Length: > 0 and <= 80 } key ||
                key.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c != '-') ||
                !keys.Add(key) ||
                !entry.TryGetProperty("reason", out var r) || r.ValueKind != JsonValueKind.String ||
                r.GetString() is not { Length: > 0 and <= 500 } reason ||
                string.IsNullOrWhiteSpace(reason) || reason != reason.Trim() || reason.Any(char.IsControl))
                return Invalid();
            dependencies.Add(new(key, reason));
        }
        return dependencies.ToArray();
    }
}
