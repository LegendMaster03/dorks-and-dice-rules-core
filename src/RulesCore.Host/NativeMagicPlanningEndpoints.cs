using RulesCore.Content;

namespace RulesCore.Host;

public static class NativeMagicPlanningEndpoints
{
    public static void MapVerifiedMagicPlanning(this RouteGroupBuilder group)
    {
        group.MapPost("/characters/magic/plan", (NativeMagicPlanRequest request,
            NativeCatalogStore store, IServiceProvider services, HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (http.Items[typeof(VerifiedCharacterSheetToolIdentity)] is not VerifiedCharacterSheetToolIdentity actor)
                return Error(401, "magic_actor_unauthenticated");
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null || request.CharacterId == Guid.Empty)
                return Error(400, "invalid_magic_request");
            if (request.RulesetId != catalog.RulesetId || request.Fingerprint != catalog.Fingerprint)
                return Error(409, "native_content_changed");
            var verifier = services.GetService<SignedNativeMagicAuthority>();
            if (verifier is null) return Error(422, "magic_authority_unavailable");
            var verified = verifier.Verify(actor.UserId, request, catalog);
            if (verified is null) return Error(422, "magic_authority_unverified");
            var result = SignedNativeMagicAuthority.Resolve(catalog, verified);
            return Results.Ok(new { contractVersion = 1, rulesetId = catalog.RulesetId,
                fingerprint = catalog.Fingerprint, characterId = request.CharacterId,
                characterRevision = request.CharacterRevision, eventId = request.EventId,
                operation = request.Operation, committed = false, result });
        });
    }
    private static IResult Error(int status, string error) => Results.Json(new { error }, statusCode: status);
}
