using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

public static class NativeMagicPlanningEndpoints
{
    public static void MapVerifiedMagicPlanning(this RouteGroupBuilder group)
    {
        group.MapGet("/characters/magic/definitions", (string fingerprint, NativeCatalogStore store,
            IConfiguration config, IServiceProvider services, HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (http.Items[typeof(VerifiedCharacterSheetToolIdentity)] is not VerifiedCharacterSheetToolIdentity)
                return Error(401, "magic_actor_unauthenticated");
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (catalog.Fingerprint != fingerprint) return Error(409, "native_content_changed");
            if (services.GetService<SignedNativeMagicAuthority>() is null) return Error(422, "magic_authority_unavailable");
            var definitions = Reviewed(config, catalog);
            return Results.Ok(new { contractVersion = 1, rulesetId = catalog.RulesetId,
                fingerprint, definitions = definitions.Select(d => new { d.DefinitionId, d.SpellId,
                    d.SourceRelease, d.SourcePage, targetKind = (int)d.TargetKind,
                    d.MinimumActualTier, d.MaximumActualTier }).ToArray() });
        });
        group.MapPost("/characters/magic/plan", (NativeMagicPlanRequest request,
            NativeCatalogStore store, IServiceProvider services, IConfiguration config, HttpContext http) =>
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
            // Only explicitly reviewed, source-matched local health definitions
            // are available through the production route. No automatic promotion.
            if (verified.Operation == "casting" &&
                verified.Casting!.Request.Phase != NativeCastingPhase.Interrupt &&
                (verified.ReviewedDefinitionId is not { } id ||
                 !Reviewed(config, catalog).Any(d => d.DefinitionId == id &&
                    d.SpellId == verified.Casting.Request.Identity.SpellId) ||
                 verified.Effect is { } effect && effect.DefinitionId != id))
                return Error(422, "magic_effect_review_unavailable");
            var reviewedModifierTargets = config.GetSection("CharacterAuthority:ReviewedOngoingMagicRollTargets")
                .GetChildren().Select(c => c.Value).OfType<string>().Take(1000).ToHashSet(StringComparer.Ordinal);
            var result = SignedNativeMagicAuthority.Resolve(catalog, verified, reviewedModifierTargets);
            return Results.Ok(new { contractVersion = 1, rulesetId = catalog.RulesetId,
                fingerprint = catalog.Fingerprint, characterId = request.CharacterId,
                characterRevision = request.CharacterRevision, eventId = request.EventId,
                operation = request.Operation, committed = false, result });
        });
    }
    private static NativeMagicDefinition[] Reviewed(IConfiguration config, NativeCatalogSnapshot catalog) =>
        config.GetSection("CharacterAuthority:ReviewedLocalMagicEffectDefinitions").GetChildren()
            .Select(c => c.Value).OfType<string>().Distinct(StringComparer.Ordinal).Take(100)
            .Select(id => NativeLocalMagicCastingComposition.LocalImmediateDefinition(catalog, id))
            .OfType<NativeMagicDefinition>().GroupBy(d => d.SpellId, StringComparer.Ordinal)
            .Where(g => g.Count() == 1).Select(g => g.Single()).ToArray();

    private static IResult Error(int status, string error) => Results.Json(new { error }, statusCode: status);
}
