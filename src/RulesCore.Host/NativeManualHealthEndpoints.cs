using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

public static class NativeManualHealthEndpoints
{
    public sealed record Request(Guid CharacterId, long CharacterRevision,
        string RulesetId, string Fingerprint, Guid EventId, string Operation,
        int Amount, bool Critical, NativeHealthState? Before);

    public static void MapVerifiedManualHealthPlanning(this RouteGroupBuilder group)
    {
        group.MapPost("/characters/health/adjust/plan", (Request request, NativeCatalogStore store, HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (http.Items[typeof(VerifiedCharacterSheetToolIdentity)] is not VerifiedCharacterSheetToolIdentity actor ||
                actor.UserId == Guid.Empty)
                return Results.Unauthorized();
            var catalog = store.Snapshot;
            if (catalog is null) return Results.StatusCode(503);
            if (request.RulesetId != "first-party-001" || request.RulesetId != catalog.RulesetId ||
                request.Fingerprint != catalog.Fingerprint)
                return Results.Conflict(new { error = "native_content_changed" });
            if (request.Before is not { } before || before.OwnerId != request.CharacterId.ToString("D") ||
                request.CharacterId == Guid.Empty || request.EventId == Guid.Empty ||
                request.CharacterRevision < 0 || before.Revision != request.CharacterRevision ||
                before.HitDice is not { Count: 0 } || request.Operation is not ("damage" or "heal" or "stabilize"))
                return Results.BadRequest(new { error = "invalid_health_adjustment" });

            var command = new NativeHealthCommand(request.EventId.ToString("D"), before.Revision,
                request.Operation switch
                {
                    "damage" => NativeHealthOperation.ApplyDamage,
                    "heal" => NativeHealthOperation.Heal,
                    _ => NativeHealthOperation.Stabilize
                },
                request.Amount);
            var result = NativeManualHealthAdjustment.Plan(before, command, request.Critical,
                new ExactHealthAuthority(before, command));
            if (result.Status != "resolved")
                return Results.Json(new { error = result.Reason ?? result.Status }, statusCode: 422);
            return Results.Ok(new
            {
                contractVersion = 1, rulesetId = catalog.RulesetId, fingerprint = catalog.Fingerprint,
                request.CharacterId, request.CharacterRevision, request.EventId, previousHealth = before, result
            });
        });
    }

    private sealed class ExactHealthAuthority(NativeHealthState before, NativeHealthCommand command)
        : INativeHealthAuthority
    {
        public bool Authorizes(NativeHealthState candidate, NativeHealthCommand requested) =>
            ReferenceEquals(before, candidate) && ReferenceEquals(command, requested);
    }
}
