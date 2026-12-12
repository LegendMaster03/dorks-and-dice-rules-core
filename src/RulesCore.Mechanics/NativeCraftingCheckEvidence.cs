using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Common evidence binding for any native procedure check. Recipe
/// identity is a caller-owned part of mechanicalContext, not a prerequisite.</summary>
public static class NativeCraftingCheckEvidence
{
    public static NativeCraftingInputBinding? Binding(NativeCraftingScope scope,
        string role, string characterId, string? contributionKey, JsonElement mechanicalContext)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (mechanicalContext.ValueKind != JsonValueKind.Object ||
            mechanicalContext.GetRawText().Length > 65536 ||
            !scope.ParticipantsForRole(role).Any(p => p.CharacterId == characterId) ||
            (contributionKey is { } key && !scope.Contributors(key).Any(c =>
                c.Role == role && c.CharacterId == characterId)))
            return null;
        return new(role, characterId, contributionKey,
            new(MechanicalContext: mechanicalContext.Clone()));
    }

    public static NativeCraftingInput Request(string inputKey, string occurrenceId,
        NativeCraftingInputBinding binding) =>
        new(inputKey, "check", OccurrenceId: occurrenceId, Binding: binding);

    public static NativeCraftingVerifiedInput? Inspect(NativeCraftingScope scope,
        string inputKey, string occurrenceId, NativeCraftingInputBinding binding,
        NativeCraftingInputOrigin permittedOrigin = NativeCraftingInputOrigin.VerifiedEvent)
    {
        var input = scope.InspectInput(inputKey, occurrenceId, binding);
        return input?.Origin == permittedOrigin ? input : null;
    }

    public static NativeCraftingVerifiedInput? Claim(NativeCraftingScope scope,
        string inputKey, string occurrenceId, NativeCraftingInputBinding binding,
        NativeCraftingInputOrigin permittedOrigin = NativeCraftingInputOrigin.VerifiedEvent)
    {
        var input = scope.GetInput(inputKey, occurrenceId, binding);
        return input?.Origin == permittedOrigin ? input : null;
    }
}
