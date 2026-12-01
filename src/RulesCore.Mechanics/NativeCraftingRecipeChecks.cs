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

/// <summary>Compatibility adapter for authored recipe check definitions. All
/// actual binding/inspection/claim operations use the generic evidence helper.</summary>
public static class NativeCraftingRecipeChecks
{
    public static NativeCraftingInputBinding? Binding(NativeCraftingScope scope,
        NativeCraftingRecipeCheckDefinition definition, string characterId,
        JsonElement mechanicalContext)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return NativeCraftingCheckEvidence.Binding(scope, definition.ParticipantRole,
            characterId, definition.ContributionKey, mechanicalContext);
    }

    public static NativeCraftingInput? Request(NativeCraftingScope scope,
        NativeCraftingRecipeCheckDefinition definition, string occurrenceId,
        string characterId, JsonElement mechanicalContext)
    {
        var binding = Binding(scope, definition, characterId, mechanicalContext);
        return binding is null ? null :
            NativeCraftingCheckEvidence.Request(definition.InputKey, occurrenceId, binding);
    }

    public static NativeCraftingVerifiedInput? Inspect(NativeCraftingScope scope,
        NativeCraftingRecipeCheckDefinition definition, string occurrenceId,
        string characterId, JsonElement mechanicalContext,
        NativeCraftingInputOrigin permittedOrigin = NativeCraftingInputOrigin.VerifiedEvent)
    {
        var binding = Binding(scope, definition, characterId, mechanicalContext);
        return binding is null ? null : NativeCraftingCheckEvidence.Inspect(
            scope, definition.InputKey, occurrenceId, binding, permittedOrigin);
    }

    public static NativeCraftingVerifiedInput? Claim(NativeCraftingScope scope,
        NativeCraftingRecipeCheckDefinition definition, string occurrenceId,
        string characterId, JsonElement mechanicalContext,
        NativeCraftingInputOrigin permittedOrigin = NativeCraftingInputOrigin.VerifiedEvent)
    {
        var binding = Binding(scope, definition, characterId, mechanicalContext);
        return binding is null ? null : NativeCraftingCheckEvidence.Claim(
            scope, definition.InputKey, occurrenceId, binding, permittedOrigin);
    }
}
