using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Build/inspect/claim the same exact occurrence and performer binding
/// for a supported authored check. The compiled procedure still resolves the
/// actual skill, roll, DC, context and consequences.</summary>
public static class NativeCraftingRecipeChecks
{
    public static NativeCraftingInputBinding? Binding(NativeCraftingScope scope,
        NativeCraftingRecipeCheckDefinition definition, string characterId,
        JsonElement mechanicalContext)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(definition);
        if (mechanicalContext.ValueKind != JsonValueKind.Object ||
            mechanicalContext.GetRawText().Length > 65536 ||
            !scope.ParticipantsForRole(definition.ParticipantRole).Any(p => p.CharacterId == characterId) ||
            (definition.ContributionKey is { } key && !scope.Contributors(key).Any(c =>
                c.Role == definition.ParticipantRole && c.CharacterId == characterId)))
            return null;
        return new(definition.ParticipantRole, characterId, definition.ContributionKey,
            new(MechanicalContext: mechanicalContext.Clone()));
    }

    public static NativeCraftingInput? Request(NativeCraftingScope scope,
        NativeCraftingRecipeCheckDefinition definition, string occurrenceId,
        string characterId, JsonElement mechanicalContext)
    {
        var binding = Binding(scope, definition, characterId, mechanicalContext);
        return binding is null ? null : new(definition.InputKey, "check",
            OccurrenceId: occurrenceId, Binding: binding);
    }

    public static NativeCraftingVerifiedInput? Inspect(NativeCraftingScope scope,
        NativeCraftingRecipeCheckDefinition definition, string occurrenceId,
        string characterId, JsonElement mechanicalContext,
        NativeCraftingInputOrigin permittedOrigin = NativeCraftingInputOrigin.VerifiedEvent)
    {
        var binding = Binding(scope, definition, characterId, mechanicalContext);
        var input = binding is null ? null : scope.InspectInput(definition.InputKey, occurrenceId, binding);
        return input?.Origin == permittedOrigin ? input : null;
    }

    public static NativeCraftingVerifiedInput? Claim(NativeCraftingScope scope,
        NativeCraftingRecipeCheckDefinition definition, string occurrenceId,
        string characterId, JsonElement mechanicalContext,
        NativeCraftingInputOrigin permittedOrigin = NativeCraftingInputOrigin.VerifiedEvent)
    {
        var binding = Binding(scope, definition, characterId, mechanicalContext);
        var input = binding is null ? null : scope.GetInput(definition.InputKey, occurrenceId, binding);
        return input?.Origin == permittedOrigin ? input : null;
    }
}
