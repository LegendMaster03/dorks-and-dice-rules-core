using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

/// <summary>
/// Independent provider must reload the actual owner, full effective
/// projection, physiology, completed rest and all participating events,
/// verify active recovery policy, and authorize the exact context/command.
/// Site delegation alone is not proof of a rest or of character ownership.
/// No default provider; an absent provider fails closed.
/// </summary>
public interface INativeRestHostAuthorityProvider
{
    Task<VerifiedNativeRestAuthorization?> VerifyAsync(Guid actorId,
        NativeRestEndpoints.Request request, CancellationToken cancellationToken);
}
public sealed record VerifiedNativeRestAuthorization(Guid CharacterId,
    NativeRestContext Context, NativeRestCommand Command, INativeRestAuthority Authority);

public static class NativeRestEndpoints
{
    public sealed record Request(Guid CharacterId, long CharacterRevision,
        string RulesetId, string Fingerprint, string RestEventId,
        NativeRestSignedEvidence? AuthorityEvidence = null);

    public static void MapVerifiedRestPlanning(this RouteGroupBuilder group)
    {
        group.MapPost("/characters/rest/plan", async (Request request,
            NativeCatalogStore store, IServiceProvider services, HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (http.Items[typeof(VerifiedCharacterSheetToolIdentity)] is not VerifiedCharacterSheetToolIdentity actor)
                return Error(401, "rest_actor_unauthenticated");
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null || request.CharacterId == Guid.Empty ||
                request.CharacterRevision is < 0 or long.MaxValue ||
                string.IsNullOrWhiteSpace(request.RestEventId) || request.RestEventId.Length > 160)
                return Error(400, "invalid_rest_request");
            if (request.RulesetId != catalog.RulesetId || request.Fingerprint != catalog.Fingerprint)
                return Error(409, "native_content_changed");
            var provider = services.GetService<INativeRestHostAuthorityProvider>();
            if (provider is null) return Error(422, "rest_authority_unavailable");
            var verified = await provider.VerifyAsync(actor.UserId, request, http.RequestAborted);
            if (verified is null || verified.CharacterId != request.CharacterId ||
                verified.Context is not { } context || verified.Command is not { } command ||
                verified.Authority is null || context.Health is null || context.Character is null ||
                context.Health.OwnerId != request.CharacterId.ToString("D") ||
                context.Health.Revision != request.CharacterRevision ||
                command.ExpectedRevision != request.CharacterRevision ||
                context.RestEventId != request.RestEventId ||
                context.Character.RulesetId != catalog.RulesetId ||
                context.Character.Fingerprint != catalog.Fingerprint)
                return Error(422, "rest_authority_unverified");

            var result = NativeRestResolution.Resolve(context, command, verified.Authority);
            if (result.Status != "resolved")
                return Results.Json(new { error = "native_rest_unresolved", result }, statusCode: 422);
            // The Sheet must compare all before-values against its own saved
            // state and commit these exact event identities with the changes.
            var events = new[] { context.RestEventId }
                .Concat(command.HitDieSpends.Select(x => x.EventId))
                .Concat(command.HealingContributions.Select(x => x.EventId)).ToArray();
            return Results.Ok(new
            {
                contractVersion = 1, rulesetId = catalog.RulesetId,
                fingerprint = catalog.Fingerprint, characterId = request.CharacterId,
                characterRevision = request.CharacterRevision, restEventId = request.RestEventId,
                committed = false, supportedScope = "verified-class-health-rest",
                eventIds = events, previousHealth = context.Health,
                previousResources = context.Character.Resources.Where(r =>
                    context.OrdinaryCasting is null ||
                    (r.Id != NativeOrdinaryCastingResourceProjection.PointsId &&
                     !r.Id.StartsWith("resource.spell-slot.", StringComparison.Ordinal))).ToArray(),
                previousOrdinaryCasting = context.OrdinaryCasting, rest = context.Rest, result
            });
        });
    }

    private static IResult Error(int status, string error) =>
        Results.Json(new { error }, statusCode: status);
}
