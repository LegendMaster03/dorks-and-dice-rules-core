using System.Text.Json;
using System.Diagnostics;
using System.Globalization;
using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

public sealed record NativeResourceActionRequest(
    NativeCharacterRequest Character, string ResourceId, int Current,
    int? Spend = null, NativeRecoveryEvent? Rest = null);

// Stateless projection, not ownership or a resource mutation request.
public sealed record NativeSpellcastingPreviewRequest(NativeCharacterRequest Character,
    string? OrdinaryProfile = null, int? HighTierMask = null);

public sealed record NativeEquipmentTrainingCoverageRequest(
    NativeEquipmentQualificationRequest Training, string EquipmentId);

public sealed record NativeConditionRollRequest(
    string RulesetId, string Fingerprint, IReadOnlyList<string> ConditionIds,
    NativeRollContext Roll, NativeEffectContext? Facts = null,
    bool DeclaredDisadvantage = false);

/// <summary>
/// Versioned, authenticated mechanics surface. Ordinary Character Sheet delegation
/// is accepted only on the public ingress; private-tunnel provenance only on the
/// private ingress. Neither surface accepts anonymous requests.
/// </summary>
public static class NativeMechanicsEndpoints
{
    public static void MapAuthenticatedNativeMechanics(this WebApplication app, bool privateTunnel)
    {
        var group = app.MapGroup(privateTunnel
            ? "/api/private/mechanics/v1" : "/api/mechanics/v1");
        group.AddEndpointFilter(async (invocation, next) =>
        {
            var validator = invocation.HttpContext.RequestServices
                .GetRequiredService<CharacterSheetMechanicsTicketValidator>();
            var failure = await validator.ValidateAsync(invocation.HttpContext, privateTunnel);
            if (failure is not null) return failure;
            // Every existing route in this group is a first-party implementation.
            // A configured foreign default must not inherit those capabilities.
            var settings = invocation.HttpContext.RequestServices.GetRequiredService<RulesCoreSettings>();
            if (settings.Ruleset.RulesetId != "first-party-001")
                return Results.Json(new { error = "unsupported_mechanic" }, statusCode: 422);
            return await next(invocation);
        });

        // Both experiments inherit the existing endpoint filter and therefore
        // the delegated/private authorization boundary of the mechanics API.
        group.MapExperimentalCombatEndpoints();

        // Raw native definitions remain on the private, source-scoped surface.
        // The ordinary delegated surface serves calculations, not unrestricted content.
        if (privateTunnel) group.MapNativeCharacterCatalog();

        // Origin preview inherits the same authenticated ingress as other mechanics.
        // No persisted state or table-authority claims are accepted by this route.
        group.MapNativeOriginPreview();
        group.MapNativeConstructPreview();
        group.MapNativeOriginDiscovery();
        group.MapNativeLifeExperiencePreview();
        // Character-owned supernatural routes have independent host-side
        // verifiers; delegation is not proof of source entitlement.
        if (!privateTunnel)
        {
            group.MapVerifiedPrimaryState();
            group.MapVerifiedManifestationPlans();
            group.MapVerifiedManifestationReads();
            group.MapNativeOriginVerifiedUnderlying();
            group.MapVerifiedBiologicalOriginPreview();
            group.MapVerifiedPermanentOriginReconstruction();
            group.MapVerifiedConstructOperatingPlan();
            group.MapVerifiedConstructSolarIntervalPlan();
            group.MapVerifiedConstructContextualPower();
            group.MapVerifiedConstructSoulCustodyPlan();
            group.MapVerifiedConstructSustenancePlan();
            group.MapVerifiedConstructModificationPlan();
            group.MapVerifiedLifeExperiencePlan();
            group.MapVerifiedCharacterTraining();
            group.MapVerifiedBardAcquisition();
            group.MapVerifiedClassDecisionPlanning();
            group.MapVerifiedGeneralFeatPlanning();
            group.MapVerifiedRestPlanning();
            group.MapVerifiedManualHealthPlanning();
            group.MapVerifiedMagicPlanning();
            group.MapVerifiedScopedSkillCheck();
            group.MapVerifiedOriginDirectChoices();
            group.MapVerifiedOriginCantripRest();
            group.MapVerifiedSupernaturalOwnershipPlans();
            group.MapVerifiedInfluenceOverlapPlans();
        }
        // Separate trusted DM-reviewed evaluation. The caller must still
        // commit any authorized result through Character Sheet's store.
        if (!privateTunnel)
        {
            group.MapNativeOriginApprovedMixedEvaluation();
            // Only the authenticated Character Sheet-delegated public ingress.
            // This calculates a source-matched bootstrap candidate, never
            // persists a spell pool or authenticates the stored character.
            group.MapNativeDirectInnateSpellLedgerBootstrap();
        }

        group.MapGet("/ruleset", (NativeCatalogStore store, IServiceProvider services) =>
        {
            var catalog = store.Snapshot;
            return catalog is null ? Error(503, "native_catalog_unavailable") : Results.Ok(new {
                contractVersion = 1,
                rulesetId = catalog.RulesetId,
                schemaVersion = catalog.SchemaVersion,
                fingerprint = catalog.Fingerprint,
                capabilities = new { characterProjection = true, resourceResolution = true,
                    actionBudgetComparison = "experimental-opt-in",
                    combatAttackCheck = "preview-no-damage",
                    combatDamagePreview = "arithmetic-no-commit",
                    spellcastingPreview = "read-only-source-scoped-subset",
                    conditionValueIsolation = true,
                    nativeSkillSourceComposition = true,
                    nativeCompetencySourceComposition = true,
                    nativeCharacterActionProjection = "partial-authored-and-equipped",
                    nativeCreatureLevelProjection = "catalog-definition-preview",
                    nativeSkillModifierComposition = true,
                    nativeOriginHitPointComposition = true,
                    nativeHitDieEntitlements = "class-occurrence-pools",
                    verifiedRestPlanning = privateTunnel ? "unavailable" : "host-authority-required",
                    nativeLongRestPolicy = privateTunnel ? "unavailable" : NativeRestResolution.FirstPartyLongRestPolicyId,
                    verifiedMagicPlanning = privateTunnel ? "unavailable" : "owner-revision-v1",
                    verifiedGeneralFeatPlanning = privateTunnel ? "unavailable" : "owner-revision-v1",
                    verifiedClassDecisionPlanning = privateTunnel ? "unavailable" : "owner-revision-v1",
                    nativeCatalogSearch = privateTunnel, nativeCatalogBatchResolve = privateTunnel,
                    nativeOptionSearch = true, advancementEligibility = "supported-subset",
                    originPreview = "stateless-first-party",
                    constructOriginPreview = "stateless-native-assembly",
                    verifiedConstructOperatingPlanning = privateTunnel ? "unavailable" : "host-authority-required",
                    verifiedConstructSolarIntervalPlanning = privateTunnel ? "unavailable" : "host-authority-required",
                    verifiedConstructContextualPower = privateTunnel ? "unavailable" : "host-authority-required",
                    verifiedConstructSoulCustodyPlanning = privateTunnel ? "unavailable" : "host-authority-required",
                    verifiedConstructSustenancePlanning = privateTunnel ? "unavailable" : "host-authority-required",
                    verifiedConstructModificationPlanning = privateTunnel ? "unavailable" : "host-authority-required",
                    originMethodDiscovery = true, originPresetDiscovery = true,
                    originChoiceCatalogDiscovery = true,
                    verifiedDirectOriginChoices = privateTunnel ? "unavailable" : "host-authority-required",
                    verifiedCantripReplacement = privateTunnel ? "unavailable" : "host-authority-required",
                    constructConfigurationDiscovery = true,
                    lifeExperiencePreview = "source-qualified-selection",
                    verifiedLifeExperiencePlanning = privateTunnel ? "unavailable" : "host-authority-required",
                    verifiedCharacterTraining = privateTunnel ? "unavailable" : "host-authority-required",
                    verifiedOrdinaryArmorTraining = privateTunnel ? "unavailable" : "owner-sources-v1",
                    verifiedScopedSkillChecks = privateTunnel ? "unavailable" : "host-authority-required",
                    biologicalAllocationPreview = NativeOriginFirstPartyBiologicalPricing.Revision,
                    originPersistence = false, originDmAdjudication = false,
                    verifiedBiologicalPreview = privateTunnel ? "unavailable" : "host-authority-required",
                    permanentOriginReconstruction = privateTunnel ? "unavailable" : "host-authority-required",
                    supernaturalPlanning = privateTunnel ? "unavailable" : "host-authority-required",
                    innateSpellLedgerBootstrap = privateTunnel ? "unavailable" : "source-matched-preview",
                    startingEquipmentResolution = "authored-grants-only",
                    inventoryProjection = "occurrence-mass-v1",
                    optionalEncumbrance = "capacity-load-v1",
                    ordinaryArmorPreview = "size-only-v2",
                    ordinaryAttackAccuracy = "owner-source-spell-basis-v1",
                    ordinaryShieldPreview = "declared-single-shield-v1",
                     equipmentTraining = "numerical-training-level",
                     manufacturingResolution = "manual-competency-subset",
                     harvestingResolution = "type-monster-manual-edits",
                    conditionRollMode = "conditional-subset",
                    creatureProjection = "partial", sourceConversion = false,
                    campaignEffectiveRules = false }
            });
        });

        // Native-only option identities and bounded presentation facets for
        // Character Sheet. No raw definitions, source bodies or private homebrew.
        group.MapGet("/catalog/options", (HttpRequest request, NativeCatalogStore store) =>
        {
            var snapshot = store.Snapshot;
            if (snapshot is null) return Error(503, "native_catalog_unavailable");
            if (request.Query.Keys.Any(key => key is not (
                "fingerprint" or "category" or "q" or "limit" or "offset")) ||
                !SingleQueryValue(request, "fingerprint", out var fingerprint) ||
                !SingleQueryValue(request, "category", out var category) ||
                !SingleQueryValue(request, "q", out var query) ||
                !SingleQueryValue(request, "limit", out var limitText) ||
                !SingleQueryValue(request, "offset", out var offsetText) ||
                category is not ("species" or "ancestry" or "class" or "subclass" or "patron" or "pact" or
                    "invocation" or "condition" or "leveled-condition" or
                    "skill" or "competency" or "monster" or "item" or
                    "feat" or "spell" or "trait" or "construct-component" or
                    "construct-power-source" or "construct-material" or
                    "construct-design" or "construct-enhancement" or
                    "upbringing" or "background") ||
                (query?.Length ?? 0) > 200 ||
                !PageNumber(limitText, 50, 1, 100, out var limit) ||
                !PageNumber(offsetText, 0, 0, 1_000_000, out var offset))
                return Error(400, "invalid_option_query");
            if (fingerprint != snapshot.Fingerprint)
                return Error(409, "ruleset_version_mismatch");
            var page = snapshot.Search(query, category, offset, limit);
            return Results.Ok(new {
                contractVersion = 1, rulesetId = snapshot.RulesetId,
                fingerprint = snapshot.Fingerprint, category,
                total = page.Total, offset = page.Offset, limit = page.Limit,
                includesLifeExperienceHierarchy = category is "upbringing" or "background",
                options = page.Items.Select(item => new {
                    id = item.Id, name = item.Name, kind = item.Category,
                    lifeExperience = LifeExperienceOption(item),
                    spellPresentation = SpellOption(item),
                    hitDieFaces = ClassHitDieFaces(item.Category, item.Definition),
                    parentClass = item.Category == "subclass" &&
                        item.Definition.TryGetProperty("parentClass", out var parentClass) &&
                        parentClass.ValueKind == JsonValueKind.String
                            ? parentClass.GetString() : null,
                    // Bounded role facet for the component browser; do not
                    // disclose source bodies or infer roles from names.
                    characteristicFamilies = NativeOriginReferenceEndpoints.OriginUsageFamilies(snapshot, item),
                    componentCategory = item.Category == "construct-component" &&
                        item.Definition.TryGetProperty("componentCategory", out var role) &&
                        role.ValueKind == JsonValueKind.String && role.GetString() is { Length: <= 160 } label
                            ? label : null
                }).ToArray()
            });
        });

        // Harvesting tables and outcomes are sourced exclusively from native
        // content and the current immutable catalog; no retired application API.
        group.MapGet("/harvesting", (string fingerprint,
            NativeCatalogStore store, HttpContext context) =>
        {
            var start = Stopwatch.GetTimestamp();
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (fingerprint != catalog.Fingerprint)
                return Error(409, "ruleset_version_mismatch");
            var result = new NativeHarvestingResolver(catalog).GetCatalog(fingerprint);
            Timing(context, "native-harvesting-catalog", start);
            return Results.Ok(result);
        });
        group.MapPost("/harvesting/resolve", (NativeHarvestingTableRequest request,
            NativeCatalogStore store, HttpContext context) =>
        {
            var start = Stopwatch.GetTimestamp();
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null) return Error(400, "invalid_harvesting_request");
            if (request.Fingerprint != catalog.Fingerprint ||
                request.RulesetId != catalog.RulesetId)
                return Error(409, "ruleset_version_mismatch");
            try
            {
                var result = new NativeHarvestingResolver(catalog).Resolve(request);
                Timing(context, "native-harvesting-table", start);
                return Results.Ok(result);
            }
            catch (Exception ex) when (ex is ArgumentException or
                KeyNotFoundException or InvalidOperationException or OverflowException)
            {
                return Error(422, "native_harvesting_unresolved");
            }
        });
        group.MapPost("/harvesting/outcome", (NativeHarvestingOutcomeRequest request,
            NativeCatalogStore store, HttpContext context) =>
        {
            var start = Stopwatch.GetTimestamp();
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request?.Table is null) return Error(400, "invalid_harvesting_request");
            if (request.Table.Fingerprint != catalog.Fingerprint ||
                request.Table.RulesetId != catalog.RulesetId)
                return Error(409, "ruleset_version_mismatch");
            try
            {
                var result = new NativeHarvestingResolver(catalog).Evaluate(request);
                Timing(context, "native-harvesting-outcome", start);
                return Results.Ok(result);
            }
            catch (Exception ex) when (ex is ArgumentException or
                KeyNotFoundException or InvalidOperationException or OverflowException)
            {
                return Error(422, "native_harvesting_unresolved");
            }
        });

        // Uses the previously implemented manufacturing check and explicitly
        // supplied manual values until all native competency facets are modeled.
        group.MapPost("/crafting/manufacturing/resolve",
            (NativeManufacturingRequest request, NativeCatalogStore store,
                HttpContext context) =>
        {
            var start = Stopwatch.GetTimestamp();
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null) return Error(400, "invalid_manufacturing_request");
            var result = new NativeCraftingResolver(catalog).ResolveManufacturing(request);
            Timing(context, "native-manufacturing", start);
            return result.Status == "resolved" ? Results.Ok(result)
                : Results.Json(result, statusCode:
                    result.Reason == "ruleset-version-mismatch" ? 409 : 422);
        });

        // Only explicit native materialization blocks may yield inventory
        // grants. Older authored package prose remains visible as unavailable
        // rather than being silently converted into concrete item identities.
        group.MapPost("/characters/starting-equipment",
            (NativeStartingEquipmentRequest request, NativeCatalogStore store,
                HttpContext context) =>
        {
            var start = Stopwatch.GetTimestamp();
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null) return Error(400, "invalid_equipment_request");
            var resolved = new NativeStartingEquipmentResolver(catalog).Resolve(request);
            Timing(context, "native-starting-equipment", start);
            return resolved.Status == "invalid"
                ? Results.Json(resolved, statusCode: resolved.Issues.Any(issue =>
                    issue.Code == "ruleset-version-mismatch") ? 409 : 400)
                : Results.Ok(resolved);
        });

        // This authenticated endpoint is a calculation surface, not an
        // entitlement issuer. A "resolved" response confirms the authored
        // scope and selected types, not ownership of the asserted origins,
        // classes, or features. The Character backend must verify those first.
        group.MapPost("/characters/equipment-training",
            (NativeEquipmentQualificationRequest request, NativeCatalogStore store,
                HttpContext context) =>
        {
            var start = Stopwatch.GetTimestamp();
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null) return Error(400, "invalid_equipment_training_request");
            var result = new NativeEquipmentQualifications(catalog).Resolve(request);
            Timing(context, "native-equipment-training", start);
            return result.Status == "invalid"
                ? Results.Json(result, statusCode: result.Issues.Any(issue =>
                    issue.Code == "ruleset-version-mismatch") ? 409 : 400)
                : Results.Ok(result);
        });

        group.MapPost("/characters/equipment-training/coverage",
            (NativeEquipmentTrainingCoverageRequest request, NativeCatalogStore store,
                HttpContext context) =>
        {
            var start = Stopwatch.GetTimestamp();
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null || request.Training is null ||
                string.IsNullOrWhiteSpace(request.EquipmentId))
                return Error(400, "invalid_equipment_training_request");
            var engine = new NativeEquipmentQualifications(catalog);
            // The coverage endpoint deliberately accepts source assertions,
            // not a prior projection or training level supplied by the caller.
            // Resolve earned training sources against the same catalog snapshot.
            var training = engine.Resolve(request.Training);
            var profile = engine.DescribeTraining(training, request.EquipmentId);
            var coverage = profile.Coverage;
            var traits = profile.Traits;
            Timing(context, "native-equipment-training-coverage", start);
            return training.Status == "invalid"
                ? Results.Json(new { training, coverage, traits },
                    statusCode: training.Issues.Any(issue =>
                        issue.Code == "ruleset-version-mismatch") ? 409 : 400)
                : Results.Ok(new { training, coverage, traits });
        });

        group.MapPost("/advancements/eligibility", (NativeEligibilityRequest request,
            NativeCatalogStore store, HttpContext context) =>
        {
            var start = Stopwatch.GetTimestamp();
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null || request.Character is null)
                return Error(400, "invalid_eligibility_request");
            var result = new NativeAdvancementEligibility(catalog).Evaluate(request);
            Timing(context, "native-advancement-eligibility", start);
            return result.Status == "invalid"
                ? Results.Json(result, statusCode: result.Requirements.Any(
                    requirement => requirement.Key == "ruleset") ? 409 : 400)
                : Results.Ok(result);
        });

        // Catalog-option presentation may need dozens of candidate decisions for
        // the same character. Evaluate against one snapshot, without issuing an
        // independent HTTP request and timing header for every visible option.
        group.MapPost("/advancements/eligibility/batch", (NativeEligibilityBatchRequest request,
            NativeCatalogStore store, HttpContext context) =>
        {
            var start = Stopwatch.GetTimestamp();
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null || request.Character is null)
                return Error(400, "invalid_eligibility_request");
            if (request.RulesetId != catalog.RulesetId || request.Fingerprint != catalog.Fingerprint ||
                request.Character.RulesetId != catalog.RulesetId ||
                request.Character.Fingerprint != catalog.Fingerprint)
                return Error(409, "ruleset_version_mismatch");
            try
            {
                var results = new NativeAdvancementEligibility(catalog)
                    .EvaluateBatch(request, context.RequestAborted);
                Timing(context, "native-advancement-eligibility-batch", start);
                // Ineligible and unresolved candidates are individual results,
                // not a failure of the whole discovery operation.
                return Results.Ok(results);
            }
            catch (ArgumentException)
            {
                return Error(400, "invalid_eligibility_batch");
            }
        });

        group.MapPost("/characters/project", (NativeCharacterRequest request,
            NativeCatalogStore store, HttpContext context) =>
        {
            var start = Stopwatch.GetTimestamp();
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            var result = new NativeCharacterProjector(catalog).Project(request, context.RequestAborted);
            Timing(context, "native-character-project", start);
            return result.Status == "invalid"
                ? Results.Json(result, statusCode: result.Issues.Any(
                    issue => issue.Code == "ruleset-version-mismatch") ? 409 : 400)
                : Results.Ok(result);
        });

        // Uses the existing native advancement evaluator and canonical
        // spell facts. Never accepts arbitrary grant scopes, origin state,
        // costs, or a requested effective caster level from a client.
        group.MapPost("/characters/spells/preview", (NativeSpellcastingPreviewRequest request,
            NativeCatalogStore store, HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request?.Character is null ||
                request.OrdinaryProfile is not (null or "spell-points" or "spell-slots") ||
                request.HighTierMask is < 0 or > 15)
                return Error(400, "invalid_spellcasting_preview");
            if (request.Character.RulesetId != catalog.RulesetId ||
                request.Character.Fingerprint != catalog.Fingerprint)
                return Error(409, "ruleset_version_mismatch");
            NativeOrdinaryCastingProfile? profile = request.OrdinaryProfile switch
            {
                "spell-points" => NativeOrdinaryCastingProfile.SpellPoints,
                "spell-slots" => NativeOrdinaryCastingProfile.SpellSlots,
                _ => null
            };
            var result = NativeCharacterSpellAccess.ProjectCasting(catalog,
                request.Character, profile, request.HighTierMask,
                cancellationToken: context.RequestAborted);
            return Results.Ok(new
            {
                contractVersion = 1, rulesetId = catalog.RulesetId,
                fingerprint = catalog.Fingerprint, committed = false,
                effectiveMechanicsReady = false, result
            });
        });

        group.MapPost("/conditions/roll-mode", (NativeConditionRollRequest request,
            NativeCatalogStore store, HttpContext context) =>
        {
            var start = Stopwatch.GetTimestamp();
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null || request.Roll is null || request.ConditionIds is null ||
                request.ConditionIds.Count > 64 ||
                request.ConditionIds.Any(id => string.IsNullOrWhiteSpace(id) || id.Length > 160))
                return Error(400, "invalid_condition_roll_request");
            if (!string.Equals(request.RulesetId, catalog.RulesetId, StringComparison.Ordinal) ||
                !string.Equals(request.Fingerprint, catalog.Fingerprint, StringComparison.Ordinal))
                return Error(409, "ruleset_version_mismatch");
            var result = NativeConditionEffects.RollMode(catalog, request.ConditionIds,
                request.Roll, request.Facts, request.DeclaredDisadvantage);
            Timing(context, "native-condition-roll", start);
            return result.Status switch
            {
                "resolved" => Results.Ok(result),
                "invalid-input" => Results.Json(result, statusCode: 400),
                _ => Results.Json(result, statusCode: 422)
            };
        });

        group.MapGet("/npc-presets/{presetId}", (string presetId, string? origin, int? level,
            NativeCatalogStore store, HttpContext context) =>
        {
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (context.Request.Query.Keys.Any(key => key is not ("origin" or "level")) ||
                context.Request.Query.Any(item => item.Value.Count != 1))
                return Error(400, "invalid_npc_preset_query");
            var result = new NativeOriginNpcPresets(catalog).Preview(presetId, origin, level);
            return result.Status switch
            {
                "preview" => Results.Ok(result),
                "unavailable" => Results.NotFound(result),
                "invalid" => Results.Json(result, statusCode: 400),
                _ => Results.Json(result, statusCode: 422)
            };
        });

        group.MapGet("/creatures/{entityId}/swarm", (string entityId, int? level, string? size,
            string? formation, string? footprint, string? attack, int? maximumHitPoints, int? currentHitPoints,
            NativeCatalogStore store, HttpContext context) =>
        {
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (entityId.Length is < 2 or > 160 || entityId.Any(c =>
                !(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '.')) ||
                context.Request.Query.Any(q => q.Value.Count != 1 || q.Key is not
                    ("level" or "size" or "formation" or "footprint" or "attack" or "maximumHitPoints" or "currentHitPoints")) ||
                formation is not (null or "loose" or "cohesive") ||
                (size is not null && NativeCombatSize.Index(size) is null) ||
                (footprint is not null && NativeCombatSize.Index(footprint) is null) ||
                attack is { Length: < 1 or > 160 } ||
                maximumHitPoints is < 2 or > 1000000 || currentHitPoints is < 0 or > 1000000)
                return Error(400, "invalid_swarm_preview");
            if (!catalog.TryGetById(entityId, out var entry) || entry?.Category != "monster")
                return Error(404, "native_monster_unavailable");
            var options = new NativeSwarmBuildOptions(
                formation == "loose" ? NativeSwarmFormation.Loose : NativeSwarmFormation.Cohesive,
                FootprintSizeId: footprint, MemberAttackId: attack, MaximumHitPoints: maximumHitPoints);
            var swarm = new NativeCreatureProjector(catalog).GenerateSwarm(
                "swarm-preview", entityId, level, options, currentHitPoints, size);
            return swarm.Status == "preview" ? Results.Ok(swarm) : Results.Json(swarm, statusCode: 422);
        });

        group.MapGet("/creatures/{entityId}/presets", (string entityId, NativeCatalogStore store) =>
        {
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (entityId.Length is < 2 or > 160 || entityId.Any(c =>
                !(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '.')))
                return Error(400, "invalid_entity_id");
            if (!catalog.TryGetById(entityId, out var record) || record?.Category != "monster")
                return Error(404, "native_monster_unavailable");
            return Results.Ok(new NativeCreatureProjector(catalog).ListLevelPresets(entityId));
        });

        group.MapGet("/creatures/{entityId}", (string entityId, int? level, bool? advanced, string? impairedComponent, string? preset,
            string? size, NativeCatalogStore store, HttpContext context) =>
        {
            var start = Stopwatch.GetTimestamp();
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (entityId.Length is < 2 or > 160 || entityId.Any(c =>
                !(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '.')))
                return Error(400, "invalid_entity_id");
            var projector = new NativeCreatureProjector(catalog);
            if (preset is not null)
            {
                var choice = projector.ListLevelPresets(entityId).FirstOrDefault(x => x.Id == preset);
                if (choice is null) return Error(404, "creature_preset_unavailable");
                level ??= choice.TotalLevel;
                size ??= choice.SizeId;
            }
            if ((advanced == true || impairedComponent is not null) && level is null)
                return Error(400, "creature_level_required");
            if (impairedComponent is { Length: > 160 }) return Error(400, "invalid_component_id");
            level ??= projector.DefaultPreviewLevel(entityId);
            if (size is not null && NativeCombatSize.Index(size) is null) return Error(400, "invalid_creature_size");
            if (size is not null && level is null) return Error(422, "creature_progression_required");
            if (level is int chosenLevel)
            {
                var preview = projector.ProjectAtLevel(entityId, chosenLevel, advanced == true, impairedComponent, size);
                Timing(context, "native-creature-level-project", start);
                return preview.Status switch
                {
                    "unavailable" => Results.NotFound(preview),
                    "unsupported" or "invalid" => Results.Json(preview, statusCode: 422),
                    _ => Results.Ok(preview)
                };
            }
            var result = projector.Project(entityId);
            Timing(context, "native-creature-project", start);
            return result.Status == "unavailable" ? Results.NotFound(result) : Results.Ok(result);
        });

        group.MapPost("/resources/resolve", (NativeResourceActionRequest request,
            NativeCatalogStore store, HttpContext context) =>
        {
            var start = Stopwatch.GetTimestamp();
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request.Character is null || string.IsNullOrWhiteSpace(request.ResourceId) ||
                (request.Spend.HasValue == request.Rest.HasValue))
                return Error(400, "invalid_resource_action");
            var projection = new NativeCharacterProjector(catalog).Project(request.Character,
                context.RequestAborted);
            if (projection.Status == "invalid") return projection.Issues.Any(
                issue => issue.Code == "ruleset-version-mismatch")
                ? Error(409, "ruleset_version_mismatch")
                : Error(400, "invalid_character_input");
            var matching = projection.Resources.Where(r => r.Id == request.ResourceId).Take(2).ToArray();
            if (matching.Length != 1) return Error(422, "resource_unavailable_or_ambiguous");
            var resource = matching[0];
            var result = request.Spend is int spend
                ? NativeResourceResolution.Spend(resource, request.Current, spend)
                : NativeResourceResolution.Recover(resource, request.Current, request.Rest!.Value);
            Timing(context, "native-resource-resolve", start);
            return result.Status is "resolved" ? Results.Ok(result)
                : Results.Json(result, statusCode: 422);
        });
    }

    private sealed record SpellOptionSummary(int? Level, string? School, string? CastingTime,
        string? Range, string? Components, string? Duration, string? SourceRelease,
        bool? Ritual, bool? Concentration, string? SourceUrl, string? SourceAttribution, string? SourceLicense,
        string[]? AttackKinds, string[]? SavingThrowAbilities, string[]? DamageTypes);

    // Reference facts only. A catalog match is neither a learned spell nor
    // an executable cast; no attack, DC, cost, upcast or eligibility is inferred.
    private static SpellOptionSummary? SpellOption(NativeRuleEntity entity)
    {
        if (entity.Category != "spell") return null;
        var definition = entity.Definition;
        static string? Text(JsonElement value, string key, int limit = 240) =>
            value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var field) &&
            field.ValueKind == JsonValueKind.String &&
            field.GetString() is { Length: > 0 } text && text.Length <= limit &&
            !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;
        static bool? Flag(JsonElement value, string key) =>
            value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var field) &&
            field.ValueKind is JsonValueKind.True or JsonValueKind.False ? field.GetBoolean() : null;

        // These arrays are explicitly authored classification tags, never
        // parsed from prose or promoted to a character-specific calculation.
        // Reject malformed collections instead of emitting partial meaning.
        static string[]? Tags(JsonElement value, string key, Func<string, string?> normalize)
        {
            if (!value.TryGetProperty(key, out var field) || field.ValueKind != JsonValueKind.Array ||
                field.GetArrayLength() is < 1 or > 12) return null;
            var result = new List<string>();
            foreach (var entry in field.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.String ||
                    entry.GetString() is not { Length: > 0 and <= 64 } raw ||
                    normalize(raw) is not { } tag) return null;
                if (!result.Contains(tag, StringComparer.Ordinal)) result.Add(tag);
            }
            return result.ToArray();
        }

        int? level = definition.TryGetProperty("level", out var rawLevel) &&
            rawLevel.ValueKind == JsonValueKind.Number && rawLevel.TryGetInt32(out var n) &&
            n is >= 0 and <= 100 ? n : null;
        definition.TryGetProperty("header", out var header);
        definition.TryGetProperty("source", out var source);
        definition.TryGetProperty("meta", out var meta);
        var release = Text(source, "release", 80);
        var school = Text(definition, "school", 80);
        // The imported SRD records encode school names as one-letter source
        // abbreviations. Expand only in that known reference format.
        if (release is "srd-5.1" or "srd-5.2.1")
            school = school switch
            {
                "A" => "Abjuration", "C" => "Conjuration", "D" => "Divination",
                "E" => "Enchantment", "V" => "Evocation", "I" => "Illusion",
                "N" => "Necromancy", "T" => "Transmutation", _ => school
            };
        var url = Text(source, "url", 1000);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var sourceUri) ||
            sourceUri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(sourceUri.UserInfo))
            url = null;
        return new(level, school,
            Text(header, "Casting Time") ?? Text(definition, "castingTime"),
            Text(header, "Range") ?? Text(definition, "range"),
            Text(header, "Components") ?? Text(definition, "components"),
            Text(header, "Duration") ?? Text(definition, "duration"),
            release, Flag(meta, "ritual") ?? Flag(definition, "ritual"),
            Flag(definition, "concentration"), url, Text(source, "attribution", 1000),
            Text(source, "license", 80),
            Tags(definition, "spellAttack", value => value switch
            {
                "M" or "melee" => "melee",
                "R" or "ranged" => "ranged",
                _ => null
            }),
            Tags(definition, "savingThrow", value => value is "strength" or "dexterity" or
                "constitution" or "intelligence" or "wisdom" or "charisma" ? value : null),
            Tags(definition, "damageInflict", value =>
                value.Any(char.IsAsciiLetterLower) &&
                value.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or ' ') &&
                value.Trim() == value ? value : null));
    }

    private sealed record LifeExperienceOptionSummary(string? ParentId, bool Selectable, string? Description);

    // Bounded class metadata for verifying persisted per-level die outcomes.
    // The catalog remains the sole authority for the die, not a Sheet lookup table.
    private static int? ClassHitDieFaces(string category, JsonElement entity)
    {
        if (category != "class" || !entity.TryGetProperty("definition", out var definition) ||
            definition.ValueKind != JsonValueKind.Object ||
            !definition.TryGetProperty("hitDie", out var die) || die.ValueKind != JsonValueKind.Object ||
            !die.TryGetProperty("number", out var count) || count.ValueKind != JsonValueKind.Number ||
            !count.TryGetInt32(out var dice) || dice != 1 ||
            !die.TryGetProperty("faces", out var faces) || faces.ValueKind != JsonValueKind.Number ||
            !faces.TryGetInt32(out var maximum) || maximum is < 1 or > 1000)
            return null;
        return maximum;
    }

    private static LifeExperienceOptionSummary? LifeExperienceOption(NativeRuleEntity entity)
    {
        if (entity.Category is not ("upbringing" or "background")) return null;

        var selectable = entity.Definition.TryGetProperty("selectable", out var flag) &&
            flag.ValueKind == JsonValueKind.True;
        string? parentId = null;
        if (entity.Definition.TryGetProperty("parent", out var parent))
        {
            if (entity.Category == "upbringing" && parent.ValueKind == JsonValueKind.String &&
                parent.GetString() is { Length: > 0 and <= 160 } candidate &&
                !string.IsNullOrWhiteSpace(candidate))
                parentId = candidate;
            else
                selectable = false;
        }

        return new(parentId, selectable, NativeOriginDiscoveryEndpoints.BoundedDescription(entity.Definition));
    }

    private static bool SingleQueryValue(HttpRequest request, string key, out string? result)
    {
        result = null;
        if (!request.Query.TryGetValue(key, out var values)) return true;
        if (values.Count != 1) return false;
        result = values[0];
        return result is not null;
    }

    private static bool PageNumber(string? text, int fallback, int min, int max, out int result)
    {
        result = fallback;
        return text is null || (int.TryParse(text, NumberStyles.None,
            CultureInfo.InvariantCulture, out result) && result >= min && result <= max);
    }

    private static IResult Error(int status, string code) =>
        Results.Json(new { error = code }, statusCode: status);

    private static void Timing(HttpContext context, string metric, long start)
    {
        var milliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        context.Response.Headers.Append("Server-Timing", metric + ";dur=" +
            milliseconds.ToString("0.###", CultureInfo.InvariantCulture));
    }
}
