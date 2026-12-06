using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Catalog opt-in for receipt-backed ordinary automatic class
/// progression, using the existing class-decision endpoint and outcome wire shape.</summary>
public static class NativeAutomaticClassAcquisition
{
    public const string DecisionId = "automatic-class-progression";
    public static string RequiredKey(string classId) => "advancement." + classId + ".verified-feature-acquisition";

    public static bool IsEnabled(JsonElement definition) =>
        definition.ValueKind == JsonValueKind.Object &&
        definition.TryGetProperty("verifiedFeatureAcquisition", out var policy) &&
        policy.ValueKind == JsonValueKind.String && policy.GetString() == "automatic-progression-v1";
}

/// <summary>Immutable evidence of one independently authorized ordinary class
/// level. Its associated spell-grant outcomes use the shared grant contract.</summary>
public sealed record NativeAutomaticClassLevelDecision(string ClassId, string ClassOccurrenceId, int ClassLevel);
