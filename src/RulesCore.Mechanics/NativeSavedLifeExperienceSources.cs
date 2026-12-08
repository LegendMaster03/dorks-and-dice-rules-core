using System.Security.Cryptography;
using System.Text;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Shared native source-local read for the owner-held saved proposal.
/// This validates source and choice identities, not ownership of the character
/// or an acquisition transaction. Never accepts a client-provided grant list.</summary>
public static class NativeSavedLifeExperienceSources
{
    public static NativeLifeExperienceResult? Resolve(NativeCatalogSnapshot catalog, NativeSavedLifeExperienceInput input,
        bool acquisition = false)
    {
        if (input is null || !NativeLifeExperienceResolver.ValidProposal(input.Proposal, independentSources: true) ||
            input.UpbringingSelectionId == Guid.Empty || input.BackgroundSelectionId == Guid.Empty ||
            (input.Proposal.UpbringingId.Length > 0) != input.UpbringingSelectionId.HasValue ||
            (input.Proposal.BackgroundId.Length > 0) != input.BackgroundSelectionId.HasValue ||
            input.UpbringingSelectionId == input.BackgroundSelectionId)
            return null;
        if (acquisition && (!input.UpbringingSelectionId.HasValue || !input.BackgroundSelectionId.HasValue)) return null;
        var resolver = new NativeLifeExperienceResolver(catalog);
        var sources = resolver.Resolve(new(input.Proposal.UpbringingId, input.Proposal.BackgroundId),
            resolveIndependentTraining: true).Sources;
        if (sources.Count is < 1 or > 17 ||
            sources.Count(source => source.SourceId == input.Proposal.UpbringingId && !source.Inherited) !=
                (input.UpbringingSelectionId.HasValue ? 1 : 0) ||
            sources.Count(source => source.SourceId == input.Proposal.BackgroundId && !source.Inherited) !=
                (input.BackgroundSelectionId.HasValue ? 1 : 0))
            return null;
        var occurrences = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            var selection = source.SourceId == input.Proposal.BackgroundId
                ? input.BackgroundSelectionId : input.UpbringingSelectionId;
            if (selection is not Guid selectedId) return null;
            var occurrence = "life:" + Convert.ToHexStringLower(SHA256.HashData(
                Encoding.UTF8.GetBytes(selectedId.ToString("D") + ":" + source.SourceId)));
            if (!occurrences.TryAdd(source.SourceId, occurrence)) return null;
        }
        return resolver.Resolve(input.Proposal,
            new NativeLifeExperienceAuthorization(occurrences, acquisition ? AcquisitionContext.Instance : SavedSourceContext.Instance),
            resolveIndependentTraining: !acquisition);
    }

    // Do not grant contextual choices or starting items without a supported
    // independent mechanical source. Acquisition retains the existing policy.
    private sealed class AcquisitionContext : INativeLifeExperienceContextAuthority
    {
        public static readonly AcquisitionContext Instance = new();
        public bool AuthorizesChoice(NativeLifeExperienceSource source, NativeLifeExperienceChoice choice, string optionId) => false;
        public NativeLifeExperienceItemProof? VerifyItem(NativeLifeExperienceSource source, NativeLifeExperienceItemIntent intent) => null;
    }

    private sealed class SavedSourceContext : INativeLifeExperienceContextAuthority
    {
        public static readonly SavedSourceContext Instance = new();
        public bool AuthorizesChoice(NativeLifeExperienceSource source, NativeLifeExperienceChoice choice, string optionId) =>
            source.SourceId == "background.guild-artisan" &&
            choice.Key == "background.guild-artisan/guild-artisan-trade" &&
            choice.Kind == "competency" &&
            choice.ContextConstraint == "appropriate-to-character-guild-trade" &&
            choice.OptionIds.Contains(optionId, StringComparer.Ordinal);
        public NativeLifeExperienceItemProof? VerifyItem(NativeLifeExperienceSource source,
            NativeLifeExperienceItemIntent intent) => null;
    }
}
