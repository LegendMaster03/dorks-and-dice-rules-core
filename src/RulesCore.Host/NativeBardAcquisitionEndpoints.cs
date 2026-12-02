using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

/// <summary>Existing owning character service must independently reload the
/// actual advancement context, source revisions and receipt history. The
/// request contains only desired choices, not earned grants or training.</summary>
public interface INativeBardAcquisitionProvider
{
    Task<VerifiedBardAcquisition?> VerifyAsync(Guid actorId,
        NativeBardAcquisitionEndpoints.Request request, CancellationToken cancellationToken);
}
public sealed record VerifiedBardAcquisition(NativeBardAcquisitionContext Context,
    INativeBardAcquisitionAuthority Authority);

public static class NativeBardAcquisitionEndpoints
{
    public sealed record Request(Guid CharacterId, long CharacterRevision, long? OriginRevision,
        string RulesetId, string Fingerprint, Guid? AdvancementOccurrenceId,
        int TargetLevel, NativeBardAcquisitionSelection Selection);

    public static void MapVerifiedBardAcquisition(this RouteGroupBuilder group)
    {
        group.MapPost("/advancements/bard/decisions/plan", async (Request request,
            NativeCatalogStore store, IServiceProvider services, HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (http.Items[typeof(VerifiedCharacterSheetToolIdentity)] is not VerifiedCharacterSheetToolIdentity actor)
                return Error(401, "advancement_actor_unauthenticated");
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null || request.CharacterId == Guid.Empty ||
                request.CharacterRevision is < 0 or long.MaxValue || request.OriginRevision is < 0 ||
                request.AdvancementOccurrenceId == Guid.Empty || request.TargetLevel is < 1 or > 20 ||
                request.Selection is null)
                return Error(400, "invalid_advancement_request");
            if (request.RulesetId != catalog.RulesetId || request.Fingerprint != catalog.Fingerprint)
                return Error(409, "native_content_changed");
            var provider = services.GetService<INativeBardAcquisitionProvider>();
            if (provider is null) return Error(422, "advancement_authority_unavailable");
            var verified = await provider.VerifyAsync(actor.UserId, request, http.RequestAborted);
            if (verified?.Context is not { } context || verified.Authority is null ||
                context.CharacterId != request.CharacterId || context.CharacterRevision != request.CharacterRevision ||
                context.OriginRevision != request.OriginRevision ||
                context.ExistingOccurrenceId != request.AdvancementOccurrenceId || context.TargetLevel != request.TargetLevel)
                return Error(422, "advancement_authority_unverified");
            var result = NativeBardAcquisition.Plan(catalog, context, request.Selection,
                verified.Authority, http.RequestAborted);
            return Results.Json(new { contractVersion = 1, catalog.RulesetId, catalog.Fingerprint,
                request.CharacterId, committed = false, result },
                statusCode: result.Status is "resolved" or "choice-required" ? 200 : 422);
        });
    }
    private static IResult Error(int status, string error) =>
        Results.Json(new { error }, statusCode: status);
}
