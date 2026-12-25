using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

// Explicit transport DTOs; no internal NativeRuleEntity (including SourcePath) is serialized.
public sealed record PublicRulesetCapabilities(bool Read, bool Write,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CreatureReferenceContractVersion = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? NpcReferenceContractVersion = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? FamiliarReferenceContractVersion = null);
public sealed record PublicRulesetSummary(string Id, int EntityCount, string Fingerprint,
    PublicRulesetCapabilities Capabilities, NativePackageMetadata? Metadata = null);
public sealed record PublicRulesetsResponse(PublicRulesetSummary[] Rulesets);
public sealed record PublicRuleSummary(string Id, string Name, string Kind);
public sealed record PublicCategoryFacet(string Kind, int Count);
public sealed record PublicRulesPage(string RulesetId, string Fingerprint, int Total, int Offset, int Limit,
    PublicCategoryFacet[] CategoryFacets, PublicRuleSummary[] Rules);
public sealed record PublicRuleDetail(string Id, string Name, string Kind, JsonElement Definition);
public sealed record PublicRuleResponse(string RulesetId, string Fingerprint, PublicRuleDetail Rule);

/// <summary>GET-only native consumer API, mapped exclusively on PublicOnly ingress.</summary>
public static class NativePublicEndpoints
{
    private static readonly Regex SafeRulesetId = new(
        "^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex SafeCategory = new(
        "^[a-zA-Z][a-zA-Z0-9-]{0,79}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex SafeRuleId = new(
        "^[a-z0-9-]+(?:\\.[a-z0-9-]+)+$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public static void MapNativePublicReferences(this WebApplication app) =>
        MapNativeReferences(app, "/api/rulesets", authenticated: false);

    // A user-scoped Site ticket authorizes the active ruleset independently of
    // its changing fingerprint. Anonymous distribution keeps its separate gate.
    public static void MapNativeAuthenticatedReferences(this WebApplication app) =>
        MapNativeReferences(app, "/api/consumer/v1/rulesets", authenticated: true);

    private static void MapNativeReferences(WebApplication app, string route, bool authenticated)
    {
        var group = app.MapGroup(route);
        group.AddEndpointFilter(async (invocation, next) =>
        {
            invocation.HttpContext.Response.Headers.CacheControl = "no-store";
            invocation.HttpContext.Response.Headers["X-Content-Type-Options"] = "nosniff";
            if (authenticated)
            {
                var validator = invocation.HttpContext.RequestServices
                    .GetRequiredService<CharacterSheetMechanicsTicketValidator>();
                var failure = await validator.ValidateDirectConsumerCatalogAsync(invocation.HttpContext);
                if (failure is not null) return failure;
                if (invocation.HttpContext.RequestServices.GetRequiredService<RulesCoreSettings>()
                        .Ruleset.RulesetId != "first-party-001")
                    return Results.Json(new { error = "catalog_access_denied" }, statusCode: 403);
            }
            return await next(invocation);
        });

        group.MapGet("", (HttpRequest request, NativeCatalogRegistry registry, NativePublicDistributionPolicy policy, NativeReferenceAccessPolicy referenceAccess) =>
        {
            // The explicit reference-access grant requires a redeemed Site ticket.
            // Publicly approved packages remain readable through either route.
            var snapshots = registry.RulesetIds.OrderBy(id => id, StringComparer.Ordinal)
                .Select(id => registry.GetStore(id).Snapshot)
                .OfType<NativeCatalogSnapshot>().ToArray();
            if (snapshots.Length == 0) return Unavailable();
            if (request.Query.Count != 0) return Results.BadRequest(new { error = "invalid_query" });
            var visible = snapshots.Where(snapshot => MayRead(snapshot, policy, referenceAccess, authenticated))
                .Select(snapshot => new PublicRulesetSummary(snapshot.RulesetId, snapshot.Count,
                    snapshot.Fingerprint, authenticated && snapshot.RulesetId == "first-party-001"
                        ? new PublicRulesetCapabilities(true, false, 1, 1,
                            ChainAdvancementId(snapshot) is null ? null : 1)
                        : new PublicRulesetCapabilities(true, false), snapshot.Metadata)).ToArray();
            return Results.Ok(new PublicRulesetsResponse(visible));
        });

        group.MapGet("/{rulesetId}/rules",
            (string rulesetId, HttpRequest request, NativeCatalogRegistry registry, RulesCoreSettings settings,
                NativePublicDistributionPolicy policy, NativeReferenceAccessPolicy referenceAccess) =>
        {
            if (!ValidRulesetId(rulesetId)) return InvalidId();
            var snapshot = SelectSnapshot(rulesetId, registry);
            if (snapshot is null)
                return rulesetId == settings.Ruleset.RulesetId ? Unavailable() : NotFound();
            if (!Matches(snapshot, policy, referenceAccess, rulesetId, authenticated)) return NotFound();

            if (request.Query.Keys.Any(key => key is not ("q" or "category" or "limit" or "offset")) ||
                !ReadQuery(request, "q", out var query) || !ReadQuery(request, "category", out var category) ||
                !ReadQuery(request, "limit", out var rawLimit) || !ReadQuery(request, "offset", out var rawOffset) ||
                (query?.Length ?? 0) > 200 ||
                (!string.IsNullOrEmpty(category) && !SafeCategory.IsMatch(category)) ||
                !PageNumber(rawLimit, 50, 1, 100, out var limit) ||
                !PageNumber(rawOffset, 0, 0, 1_000_000, out var offset))
                return Results.BadRequest(new { error = "invalid_query" });

            var page = snapshot.Search(query, category, offset, limit);
            return Results.Ok(new PublicRulesPage(snapshot.RulesetId, snapshot.Fingerprint, page.Total,
                page.Offset, page.Limit,
                snapshot.CountsByCategory.OrderBy(p => p.Key, StringComparer.Ordinal)
                    .Select(p => new PublicCategoryFacet(p.Key, p.Value)).ToArray(),
                page.Items.Select(e => new PublicRuleSummary(e.Id, e.Name, e.Category)).ToArray()));
        });

        group.MapGet("/{rulesetId}/rules/{ruleId}",
            (string rulesetId, string ruleId, HttpRequest request, NativeCatalogRegistry registry, RulesCoreSettings settings,
                NativePublicDistributionPolicy policy, NativeReferenceAccessPolicy referenceAccess) =>
        {
            if (!ValidRulesetId(rulesetId) || ruleId.Length > 160 || !SafeRuleId.IsMatch(ruleId))
                return InvalidId();
            var snapshot = SelectSnapshot(rulesetId, registry);
            if (snapshot is null)
                return rulesetId == settings.Ruleset.RulesetId ? Unavailable() : NotFound();
            if (!Matches(snapshot, policy, referenceAccess, rulesetId, authenticated)) return NotFound();
            if (request.Query.Count != 0) return Results.BadRequest(new { error = "invalid_query" });
            if (!snapshot.TryGetById(ruleId, out var rule) || rule is null)
                return Results.NotFound(new { error = "rule_not_found" });
            return Results.Ok(new PublicRuleResponse(snapshot.RulesetId, snapshot.Fingerprint,
                new PublicRuleDetail(rule.Id, rule.Name, rule.Category, rule.Definition)));
        });
        if (authenticated)
        {
            group.MapGet("/{rulesetId}/creature-reference/{ruleId}",
                (string rulesetId, string ruleId, HttpRequest request, NativeCatalogRegistry registry,
                    NativePublicDistributionPolicy policy, NativeReferenceAccessPolicy access) =>
                        ProjectReference(rulesetId, ruleId, request, registry, policy, access, npc: false));
            group.MapGet("/{rulesetId}/npc-reference/{ruleId}",
                (string rulesetId, string ruleId, HttpRequest request, NativeCatalogRegistry registry,
                    NativePublicDistributionPolicy policy, NativeReferenceAccessPolicy access) =>
                        ProjectReference(rulesetId, ruleId, request, registry, policy, access, npc: true));
            group.MapGet("/{rulesetId}/familiar-reference/{ruleId}",
                (string rulesetId, string ruleId, HttpRequest request, NativeCatalogRegistry registry,
                    NativePublicDistributionPolicy policy, NativeReferenceAccessPolicy access) =>
                        ProjectFamiliarReference(rulesetId, ruleId, request, registry, policy, access));
        }
    }

    private static IResult ProjectReference(string rulesetId, string ruleId, HttpRequest request,
        NativeCatalogRegistry registry, NativePublicDistributionPolicy policy, NativeReferenceAccessPolicy access,
        bool npc)
    {
        if (rulesetId != "first-party-001") return NotFound();
        var snapshot = SelectSnapshot(rulesetId, registry);
        if (snapshot is null) return Unavailable();
        if (!Matches(snapshot, policy, access, rulesetId, authenticated: true)) return NotFound();

        var selectionKey = npc ? "origin" : "preset";
        if (ruleId.Length > 160 || !SafeRuleId.IsMatch(ruleId) ||
            request.Query.Keys.Any(key => key != "fingerprint" && key != "level" && key != selectionKey) ||
            !ReadQuery(request, "fingerprint", out var fingerprint) || string.IsNullOrWhiteSpace(fingerprint) ||
            fingerprint.Length > 160 || !ReadQuery(request, "level", out var rawLevel) ||
            !PageNumber(rawLevel, 1, 1, 1000, out var level) || !ReadQuery(request, selectionKey, out var selection) ||
            selection is { Length: 0 or > 160 })
            return Results.BadRequest(new { error = "invalid_query" });
        if (!string.Equals(fingerprint, snapshot.Fingerprint, StringComparison.Ordinal))
            return Results.Json(new { error = "ruleset_version_mismatch" }, statusCode: 409);
        if (!snapshot.TryGetById(ruleId, out var entry) ||
            !string.Equals(ruleId, entry?.Id, StringComparison.Ordinal) ||
            entry?.Category != (npc ? "originNpcPreset" : "monster"))
            return Results.NotFound(new { error = "rule_not_found" });

        if (npc)
        {
            const int minimumLevel = 1, maximumLevel = 20;
            if (level > maximumLevel)
                return Results.Json(new { error = "level_outside_authored_range" }, statusCode: 422);
            var result = new NativeOriginNpcPresets(snapshot).Preview(ruleId, selection, rawLevel is null ? null : level);
            return result.Status == "preview"
                ? Results.Ok(new { contractVersion = 1, rulesetId, fingerprint, ruleId, minimumLevel, maximumLevel, result })
                : Results.Json(result, statusCode: result.Status == "invalid" ? 400 : 422);
        }

        var projector = new NativeCreatureProjector(snapshot);
        if (projector.AuthoredLevelRange(ruleId) is not { } range)
            return Results.NotFound(new { error = "creature_progression_unavailable" });
        var presets = projector.ListLevelPresets(ruleId);
        var preset = selection is null ? null : presets.SingleOrDefault(x => x.Id == selection);
        if (selection is not null && preset is null)
            return Results.NotFound(new { error = "creature_preset_not_found" });
        if (selection is null && rawLevel is null &&
            entry.Definition.TryGetProperty("definition", out var body) && body.ValueKind == JsonValueKind.Object &&
            body.TryGetProperty("defaultPresetId", out var defaultId) && defaultId.ValueKind == JsonValueKind.String)
            preset = presets.SingleOrDefault(x => x.Id == defaultId.GetString());
        if (rawLevel is null) level = preset?.TotalLevel ?? range.Minimum;
        if (level < range.Minimum || level > range.Maximum)
            return Results.Json(new { error = "level_outside_authored_range" }, statusCode: 422);
        var preview = projector.ProjectAtLevel(ruleId, level, sizeOverride: preset?.SizeId);
        return preview.Status is "resolved" or "partial"
            ? Results.Ok(new { contractVersion = 1, rulesetId, fingerprint, ruleId,
                minimumLevel = range.Minimum, maximumLevel = range.Maximum, selectedPresetId = preset?.Id, presets, preview })
            : Results.Json(preview, statusCode: 422);
    }

    private static string? ChainAdvancementId(NativeCatalogSnapshot snapshot)
    {
        if (!snapshot.TryGetById("pact.warlock.chain", out var pact) || pact?.Category != "pact" ||
            !pact.Definition.TryGetProperty("creatureAdvancementIds", out var ids) ||
            ids.ValueKind != JsonValueKind.Array || ids.GetArrayLength() != 1 ||
            ids[0].ValueKind != JsonValueKind.String || ids[0].GetString() is not { } id ||
            !snapshot.TryGetById(id, out var advancement) || advancement?.Category != "creature-advancement")
            return null;
        return id;
    }

    // Hypothetical standard acquisition, not a check of a saved character, DM
    // exception, relationship, or combat entitlement. There is no write route.
    private static IResult ProjectFamiliarReference(string rulesetId, string ruleId, HttpRequest request,
        NativeCatalogRegistry registry, NativePublicDistributionPolicy policy, NativeReferenceAccessPolicy access)
    {
        if (rulesetId != "first-party-001") return NotFound();
        var snapshot = SelectSnapshot(rulesetId, registry);
        if (snapshot is null) return Unavailable();
        if (!Matches(snapshot, policy, access, rulesetId, authenticated: true)) return NotFound();
        if (ruleId.Length > 160 || !SafeRuleId.IsMatch(ruleId) ||
            request.Query.Keys.Any(key => key is not ("fingerprint" or "warlockLevel" or "warlockSize")) ||
            !ReadQuery(request, "fingerprint", out var fingerprint) || string.IsNullOrWhiteSpace(fingerprint) ||
            fingerprint.Length > 160 || !ReadQuery(request, "warlockLevel", out var rawLevel) ||
            !PageNumber(rawLevel, 1, 1, 20, out var level) ||
            !ReadQuery(request, "warlockSize", out var sizeId) || NativeCombatSize.Index(sizeId) is not int warlockSize)
            return Results.BadRequest(new { error = "invalid_query" });
        if (fingerprint != snapshot.Fingerprint)
            return Results.Json(new { error = "ruleset_version_mismatch" }, statusCode: 409);
        if (ChainAdvancementId(snapshot) is not { } advancementId ||
            !snapshot.TryGetById(ruleId, out var entry) || entry?.Category != "monster")
            return Results.NotFound(new { error = "familiar_reference_unavailable" });

        var projector = new NativeCreatureProjector(snapshot);
        if (projector.AuthoredLevelRange(ruleId) is not { Minimum: 1 })
            return Results.Json(new { error = "familiar_level_one_required" }, statusCode: 422);
        var basis = projector.ProjectAtLevel(ruleId, 1);
        if (NativeCombatSize.Index(basis.SizeId) is not int familiarSize || familiarSize > warlockSize)
            return Results.Json(new { error = "familiar_size_ineligible" }, statusCode: 422);
        var result = projector.ProjectGovernedNativeReference(ruleId, advancementId, level);
        if (result.Creature is not { } preview ||
            preview.Values.GetValueOrDefault("hit-points.maximum")?.Status != "resolved")
            return Results.Json(new { error = "familiar_progression_unavailable" }, statusCode: 422);
        return Results.Ok(new { contractVersion = 1, rulesetId, fingerprint, ruleId,
            warlockLevel = level, nativeCreatureLevel = preview.CreatureLevel,
            deepenedPact = level >= 5, preview });
    }

    private static NativeCatalogSnapshot? SelectSnapshot(string rulesetId, NativeCatalogRegistry registry) =>
        registry.TryGetStore(rulesetId, out var store) ? store!.Snapshot : null;

    internal static bool MayRead(NativeCatalogSnapshot snapshot, NativePublicDistributionPolicy policy,
        NativeReferenceAccessPolicy referenceAccess, bool authenticated) =>
        (authenticated && referenceAccess.Allows(snapshot)) || policy.Allows(snapshot);

    private static bool Matches(NativeCatalogSnapshot snapshot, NativePublicDistributionPolicy policy,
        NativeReferenceAccessPolicy referenceAccess, string rulesetId, bool authenticated) =>
        string.Equals(rulesetId, snapshot.RulesetId, StringComparison.Ordinal) &&
        (MayRead(snapshot, policy, referenceAccess, authenticated));

    private static bool ValidRulesetId(string id) => id.Length <= 80 && SafeRulesetId.IsMatch(id);
    private static IResult NotFound() => Results.NotFound(new { error = "ruleset_not_found" });
    private static IResult InvalidId() => Results.BadRequest(new { error = "invalid_id" });
    private static IResult Unavailable() =>
        Results.Json(new { error = "native_catalog_unavailable" }, statusCode: 503);

    private static bool ReadQuery(HttpRequest request, string key, out string? value)
    {
        value = null;
        if (!request.Query.TryGetValue(key, out var values)) return true;
        if (values.Count != 1) return false;
        value = values[0];
        return value is not null;
    }

    private static bool PageNumber(string? value, int fallback, int min, int max, out int result)
    {
        result = fallback;
        if (value is null) return true;
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out result) &&
               result >= min && result <= max;
    }
}
