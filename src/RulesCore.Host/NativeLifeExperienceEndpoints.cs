using System.Security.Cryptography;
using System.Text;
using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

/// <summary>
/// Reload the character's selected/earned Life Experiences and exact current
/// revision. Verify the proposed selections, source occurrences, contextual
/// eligibility and ordinary inventory definitions independently. A Site
/// delegation ticket or a browser-originated selection is not that proof.
/// </summary>
public interface INativeLifeExperienceHostAuthorityProvider
{
    Task<VerifiedLifeExperienceHostAuthorization?> VerifyAsync(Guid actorId,
        NativeLifeExperienceEndpoints.VerifiedRequest request, CancellationToken cancellationToken);
}

public sealed record VerifiedLifeExperienceHostAuthorization(Guid CharacterId,
    long OriginRevision, NativeLifeExperienceAuthorization Authorization, long? CharacterRevision = null);

/// <summary>
/// Verify the character's current source occurrences and actual check event.
/// The returned baseline must be the already resolved ordinary check total
/// and its proficiency contribution, not arbitrary client-supplied numbers.
/// </summary>
public interface INativeScopedSkillCheckHostAuthorityProvider
{
    Task<VerifiedScopedSkillCheckHostAuthorization?> VerifyAsync(Guid actorId,
        NativeLifeExperienceEndpoints.ScopedCheckRequest request, CancellationToken cancellationToken);
}
public sealed record VerifiedScopedSkillCheckHostAuthorization(Guid CharacterId,
    long OriginRevision, string CheckEventId, NativeScopedSkillCheckInput Input);

public static class NativeLifeExperienceEndpoints
{
    public sealed record PreviewRequest(string RulesetId, string Fingerprint,
        NativeLifeExperienceProposal Proposal);
    public sealed record VerifiedRequest(Guid CharacterId, long OriginRevision,
        string RulesetId, string Fingerprint, NativeLifeExperienceProposal Proposal,
        long? CharacterRevision = null, LifeExperienceSignedEvidence? AuthorityEvidence = null,
        SavedSourceSelection? SavedSources = null);
    public sealed record SavedSourceSelection(Guid? UpbringingSelectionId, Guid? BackgroundSelectionId);

    public static void MapNativeLifeExperiencePreview(this RouteGroupBuilder group)
    {
        group.MapPost("/origins/life-experiences/preview", (PreviewRequest request,
            NativeCatalogStore store, HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null || !NativeLifeExperienceResolver.ValidProposal(request.Proposal, independentSources: true))
                return Error(400, "invalid_life_experience_request");
            if (request.RulesetId != catalog.RulesetId || request.Fingerprint != catalog.Fingerprint)
                return Error(409, "native_content_changed");
            var partial = request.Proposal.UpbringingId.Length == 0 || request.Proposal.BackgroundId.Length == 0;
            // Discovery of a single selected source is a read-only preview.
            // Complete acquisition still requires the two-source contract.
            var result = new NativeLifeExperienceResolver(catalog).Resolve(request.Proposal,
                resolveIndependentTraining: partial);
            return Results.Ok(new
            {
                contractVersion = 1, rulesetId = catalog.RulesetId, fingerprint = catalog.Fingerprint,
                previewOnly = true, committed = false, result
            });
        });
    }

    public static void MapVerifiedLifeExperiencePlan(this RouteGroupBuilder group)
    {
        group.MapPost("/origins/life-experiences/verified-plan", async (VerifiedRequest request,
            NativeCatalogStore store, IServiceProvider services, HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            if (context.Items[typeof(VerifiedCharacterSheetToolIdentity)]
                is not VerifiedCharacterSheetToolIdentity actor)
                return Error(401, "origin_actor_unauthenticated");
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null || request.CharacterId == Guid.Empty || request.OriginRevision < 0 ||
                request.CharacterRevision is < 0 ||
                (request.OriginRevision == 0 && (request.CharacterRevision is null ||
                    (request.AuthorityEvidence is null && request.SavedSources is null))) ||
                !NativeLifeExperienceResolver.ValidProposal(request.Proposal, request.SavedSources is not null))
                return Error(400, "invalid_life_experience_request");
            if (request.RulesetId != catalog.RulesetId || request.Fingerprint != catalog.Fingerprint)
                return Error(409, "native_content_changed");
            // The authenticated character-owning service may supply its saved
            // source selections directly. This branch calculates source-local
            // benefits only; it never certifies history or commits inventory.
            if (request.SavedSources is { } saved)
            {
                if (request.CharacterRevision is not >= 0 ||
                    request.AuthorityEvidence is not null ||
                    saved.UpbringingSelectionId == Guid.Empty ||
                    saved.BackgroundSelectionId == Guid.Empty ||
                    (request.Proposal.UpbringingId.Length > 0) != saved.UpbringingSelectionId.HasValue ||
                    (request.Proposal.BackgroundId.Length > 0) != saved.BackgroundSelectionId.HasValue ||
                    saved.UpbringingSelectionId == saved.BackgroundSelectionId)
                    return Error(400, "invalid_saved_life_experience_sources");
                var resolver = new NativeLifeExperienceResolver(catalog);
                var sources = resolver.Resolve(new(request.Proposal.UpbringingId, request.Proposal.BackgroundId),
                    resolveIndependentTraining: true).Sources;
                if (sources.Count is < 1 or > 17 ||
                    sources.Count(source => source.SourceId == request.Proposal.UpbringingId && !source.Inherited) !=
                        (saved.UpbringingSelectionId.HasValue ? 1 : 0) ||
                    sources.Count(source => source.SourceId == request.Proposal.BackgroundId && !source.Inherited) !=
                        (saved.BackgroundSelectionId.HasValue ? 1 : 0))
                    return Error(422, "life_experience_sources_unresolved");
                var occurrences = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var source in sources)
                {
                    var selection = source.SourceId == request.Proposal.BackgroundId
                        ? saved.BackgroundSelectionId : saved.UpbringingSelectionId;
                    if (selection is not Guid selectedId)
                        return Error(422, "life_experience_sources_unresolved");
                    var occurrence = "life:" + Convert.ToHexStringLower(SHA256.HashData(
                        Encoding.UTF8.GetBytes(selectedId.ToString("D") + ":" + source.SourceId)));
                    if (!occurrences.TryAdd(source.SourceId, occurrence))
                        return Error(422, "life_experience_sources_unresolved");
                }
                var evaluated = resolver.Resolve(request.Proposal,
                    new NativeLifeExperienceAuthorization(occurrences, SavedSourceContext.Instance),
                    resolveIndependentTraining: true);
                return Results.Ok(new
                {
                    contractVersion = 1, rulesetId = catalog.RulesetId, fingerprint = catalog.Fingerprint,
                    characterId = request.CharacterId, originRevision = request.OriginRevision,
                    characterRevision = request.CharacterRevision,
                    previewOnly = true, committed = false, supportedScope = "saved-source-training",
                    result = evaluated
                });
            }
            var provider = services.GetService<INativeLifeExperienceHostAuthorityProvider>();
            if (provider is null) return Error(422, "life_experience_authority_unavailable");
            var verified = await provider.VerifyAsync(actor.UserId, request, context.RequestAborted);
            if (verified is null || verified.CharacterId != request.CharacterId ||
                verified.OriginRevision != request.OriginRevision || verified.Authorization is null ||
                verified.CharacterRevision != request.CharacterRevision)
                return Error(422, "life_experience_authority_unverified");
            var result = new NativeLifeExperienceResolver(catalog).Resolve(request.Proposal, verified.Authorization);
            return Results.Json(new
            {
                contractVersion = 1, rulesetId = catalog.RulesetId, fingerprint = catalog.Fingerprint,
                characterId = request.CharacterId, originRevision = request.OriginRevision,
                characterRevision = request.CharacterRevision,
                previewOnly = true, committed = false, result
            }, statusCode: result.EarnedProjection is not null ? 200 : 422);
        });
    }

    public sealed record ScopedCheckRequest(Guid CharacterId, long OriginRevision,
        string RulesetId, string Fingerprint, string CheckEventId);

    public static void MapVerifiedScopedSkillCheck(this RouteGroupBuilder group)
    {
        group.MapPost("/origins/life-experiences/scoped-check/resolve", async (
            ScopedCheckRequest request, NativeCatalogStore store, IServiceProvider services, HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            if (context.Items[typeof(VerifiedCharacterSheetToolIdentity)]
                is not VerifiedCharacterSheetToolIdentity actor)
                return Error(401, "origin_actor_unauthenticated");
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null || request.CharacterId == Guid.Empty || request.OriginRevision < 1 ||
                string.IsNullOrWhiteSpace(request.CheckEventId) || request.CheckEventId.Length > 200)
                return Error(400, "invalid_scoped_check_request");
            if (request.RulesetId != catalog.RulesetId || request.Fingerprint != catalog.Fingerprint)
                return Error(409, "native_content_changed");
            var provider = services.GetService<INativeScopedSkillCheckHostAuthorityProvider>();
            if (provider is null) return Error(422, "scoped_check_authority_unavailable");
            var verified = await provider.VerifyAsync(actor.UserId, request, context.RequestAborted);
            if (verified?.Input is null || verified.CharacterId != request.CharacterId ||
                verified.OriginRevision != request.OriginRevision || verified.CheckEventId != request.CheckEventId)
                return Error(422, "scoped_check_authority_unverified");
            var result = new NativeScopedSkillCheckResolver(catalog).Resolve(verified.Input);
            return Results.Json(new
            {
                contractVersion = 1, rulesetId = catalog.RulesetId, fingerprint = catalog.Fingerprint,
                characterId = request.CharacterId, originRevision = request.OriginRevision,
                checkEventId = request.CheckEventId, committed = false, result
            }, statusCode: result.Status == "resolved" ? 200 : 422);
        });
    }

    private sealed class SavedSourceContext : INativeLifeExperienceContextAuthority
    {
        public static readonly SavedSourceContext Instance = new();
        public bool AuthorizesChoice(NativeLifeExperienceSource source, NativeLifeExperienceChoice choice,
            string optionId) =>
            // The selected craft is itself the player's declaration of their
            // guild trade. The native finite category and count are already
            // checked by the resolver. No separate proof of a fictional trade
            // is needed to grant this ordinary rank. Other contextual effects,
            // languages, and inventory remain outside this bounded read.
            source.SourceId == "background.guild-artisan" &&
            choice.Key == "background.guild-artisan/guild-artisan-trade" &&
            choice.Kind == "competency" &&
            choice.ContextConstraint == "appropriate-to-character-guild-trade" &&
            choice.OptionIds.Contains(optionId, StringComparer.Ordinal);
        public NativeLifeExperienceItemProof? VerifyItem(NativeLifeExperienceSource source,
            NativeLifeExperienceItemIntent intent) => null;
    }

    private static IResult Error(int status, string code) =>
        Results.Json(new { error = code }, statusCode: status);
}
