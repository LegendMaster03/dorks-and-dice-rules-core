using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

public sealed record VerifiedNativeRestAuthorization(Guid CharacterId,
    NativeRestContext Context, NativeRestCommand Command, INativeRestAuthority Authority);

public static class NativeRestEndpoints
{
    public sealed record Request(Guid CharacterId, long CharacterRevision,
        string RulesetId, string Fingerprint, string RestEventId,
        NativeRestContext? Context = null, NativeRestCommand? Command = null);

    public static void MapVerifiedRestPlanning(this RouteGroupBuilder group)
    {
        group.MapPost("/characters/rest/plan", (Request request,
            NativeCatalogStore store, HttpContext http) =>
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
            var verified = Validate(actor.UserId, request, catalog.RulesetId, catalog.Fingerprint);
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

    // The Site-delegated caller loads persisted before-state and establishes
    // completion. Core binds the detached calculation to that exact request.
    public static VerifiedNativeRestAuthorization? Validate(Guid actorId,
        Request request, string rulesetId, string fingerprint)
    {
        if (actorId == Guid.Empty || request is null || request.CharacterId == Guid.Empty ||
            request.CharacterRevision is < 0 or long.MaxValue ||
            request.RulesetId != rulesetId || request.Fingerprint != fingerprint ||
            string.IsNullOrWhiteSpace(request.RestEventId) || request.RestEventId.Length > 160 ||
            request.Context is not { } context || request.Command is not { } command ||
            context.Health is not { } health || context.Character is not { } character ||
            context.RestEventId != request.RestEventId ||
            health.OwnerId != request.CharacterId.ToString("D") ||
            health.Revision != request.CharacterRevision ||
            command.ExpectedRevision != request.CharacterRevision ||
            character.ContractVersion != 1 || character.RulesetId != rulesetId ||
            character.Fingerprint != fingerprint)
            return null;
        return new(request.CharacterId, context, command, new ExactAuthority(context, command));
    }

    private sealed class ExactAuthority(NativeRestContext context, NativeRestCommand command)
        : INativeRestAuthority
    {
        public bool Authorizes(NativeRestContext candidate, NativeRestCommand requested) =>
            ReferenceEquals(context, candidate) && ReferenceEquals(command, requested);
    }

    private static IResult Error(int status, string error) =>
        Results.Json(new { error }, statusCode: status);
}
