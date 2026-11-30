using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Value payload for an explicitly dynamic creator-derived property.
/// It identifies a creator and exact authored definition, not an executable
/// effect. The source occurrence remains on the shared NativeCraftingProperty.</summary>
public sealed record NativeCraftingRecipeCreatorBinding(NativeCraftingReference Recipe,
    string PropertyId, string MechanicKey, string CharacterId, long CreationRevision,
    string ParticipantRole, string EvidenceId, string? ContributionKey = null);

/// <summary>Opt-in creator property capture and explicit dynamic binding.
/// Actual mechanical values are provided by supported compiled derivations
/// using independently verified character/feature facts. General item/effect
/// application and authorization remain outside this helper.</summary>
public static class NativeCraftingRecipeCreatorProperties
{
    public static NativeCraftingProperty? Create(NativeCraftingScope scope,
        NativeCraftingRecipePropertyDefinition authored, string role, string characterId,
        Func<NativeCraftingParticipant, JsonElement?> resolveValue, string? contributionKey = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(authored);
        ArgumentNullException.ThrowIfNull(resolveValue);
        if (!Id(authored.Id) || !ReferenceValid(authored.Definition) ||
            authored.Derivation is null || !Id(authored.Derivation.Key) ||
            !Id(role) || !Id(characterId) ||
            (contributionKey is not null && !Id(contributionKey)))
            return null;
        var creator = scope.ParticipantsForRole(role).SingleOrDefault(p => p.CharacterId == characterId);
        if (creator is null || creator.StateRevision < 0 || !Id(creator.EvidenceId) ||
            (contributionKey is not null && !scope.Contributors(contributionKey)
                .Any(c => c.Role == role && c.CharacterId == characterId)))
            return null;

        // Evaluate at creation even for a dynamic property: an unsupported
        // creator value cannot be converted into an apparently valid binding.
        var value = resolveValue(creator);
        if (!ValidValue(value)) return null;
        if (!authored.Dynamic)
            return new(authored.Id, authored.Definition, creator.EvidenceId, value!.Value.Clone());

        if (!ReferenceValid(scope.Recipe?.Reference)) return null;
        var binding = new NativeCraftingRecipeCreatorBinding(scope.Recipe!.Reference,
            authored.Id, authored.Derivation.Key, creator.CharacterId, creator.StateRevision,
            role, creator.EvidenceId, contributionKey);
        return new(authored.Id, authored.Definition, creator.EvidenceId,
            NativeCraftingRecipeDefinitionCodec.Encode(binding));
    }

    /// <summary>Structural binding validation for the compiled product builder.
    /// A dynamic property is not allowed to silently store a captured number.</summary>
    public static NativeCraftingRecipeCreatorBinding? ReadBinding(
        NativeCraftingProperty property, NativeCraftingRecipePropertyDefinition authored)
    {
        if (!authored.Dynamic || property.PropertyId != authored.Id ||
            property.Definition != authored.Definition || property.Value is not { } value ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeCreatorBinding>(value, out var binding) ||
            binding is null || !ReferenceValid(binding.Recipe) ||
            binding.PropertyId != authored.Id || binding.MechanicKey != authored.Derivation.Key ||
            !Id(binding.CharacterId) || binding.CreationRevision < 0 || !Id(binding.ParticipantRole) ||
            !Id(binding.EvidenceId) || binding.EvidenceId != property.SourceOccurrenceId ||
            (binding.ContributionKey is not null && !Id(binding.ContributionKey)))
            return null;
        return binding;
    }

    /// <summary>Read the value of an explicitly dynamic property. The caller
    /// must independently verify the item occurrence, exact authorized recipe,
    /// current creator revision, and applicable compiled derivation. This does
    /// not alter the property, item, creator or evidence.</summary>
    public static JsonElement? ResolveDynamic(NativeCraftingProperty property,
        NativeCraftingRecipePropertyDefinition authored, NativeCraftingReference authorizedRecipe,
        NativeCraftingParticipant? verifiedCreator,
        Func<NativeCraftingParticipant, JsonElement?> resolveValue)
    {
        ArgumentNullException.ThrowIfNull(resolveValue);
        var binding = ReadBinding(property, authored);
        if (binding is null || binding.Recipe != authorizedRecipe || verifiedCreator is null ||
            verifiedCreator.CharacterId != binding.CharacterId ||
            verifiedCreator.StateRevision < binding.CreationRevision || !Id(verifiedCreator.EvidenceId))
            return null;
        var value = resolveValue(verifiedCreator);
        return ValidValue(value) ? value!.Value.Clone() : null;
    }

    private static bool ValidValue(JsonElement? value) =>
        value is { } v && v.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null) &&
        v.GetRawText().Length <= 65536;
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 200;
    private static bool ReferenceValid(NativeCraftingReference? value) =>
        value is not null && Id(value.DefinitionId) && Id(value.SourceId) && Id(value.Revision);
}
