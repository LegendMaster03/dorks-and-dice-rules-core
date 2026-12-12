using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

/// <summary>
/// A deliberately stateless construction preview. This endpoint never trusts a browser
/// as the source of a previously authorized profile, grant, Rite, or DM decision.
/// Persisted updates require an independent character-scoped server operation.
/// </summary>
public static partial class NativeOriginApiEndpoints
{
    public sealed record PreviewRequest(
        string RulesetId, string? Fingerprint, NativeOriginProposal Proposal,
        int? CharacterLevel = null);

    public sealed record ConstructPreviewRequest(
        string RulesetId, string Fingerprint, NativeOriginProposal Proposal,
        NativeConstructAssemblyRequest Assembly);

    /// <summary>
    /// This call is for Character Sheet's *server-side* DM approval operation.
    /// The group filter must first redeem a Site delegation ticket and attach
    /// VerifiedCharacterSheetToolIdentity. It does not mutate a character.
    /// </summary>
    public sealed record ApprovedMixedRequest(
        string RulesetId, string? Fingerprint, Guid CharacterId,
        Guid CampaignId, string ApprovalEvidenceId, NativeOriginProposal Proposal,
        int? CharacterLevel = null);

    public static void MapNativeOriginApprovedMixedEvaluation(this RouteGroupBuilder group)
    {
        group.MapPost("/origins/evaluate-approved-mixed", (
            ApprovedMixedRequest request, NativeCatalogStore store, HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null || request.Proposal is null ||
                request.CharacterId == Guid.Empty || request.CampaignId == Guid.Empty ||
                string.IsNullOrWhiteSpace(request.ApprovalEvidenceId) ||
                request.ApprovalEvidenceId.Length > 200 ||
                !string.Equals(request.RulesetId, catalog.RulesetId, StringComparison.Ordinal))
                return Error(400, "invalid_approved_mixed_request");

            // Identity is Site-introspected once by the parent group filter.
            // A browser-supplied actor, campaign role or arbitrary Site context
            // must not be used to satisfy this authorization boundary.
            if (!context.Items.TryGetValue(typeof(VerifiedCharacterSheetToolIdentity),
                    out var verified) ||
                verified is not VerifiedCharacterSheetToolIdentity identity ||
                !identity.Campaigns.Any(campaign =>
                    campaign.Id == request.CampaignId &&
                    string.Equals(campaign.Role, "DM",
                        StringComparison.OrdinalIgnoreCase)))
                return Error(403, "campaign_dm_authority_required");

            var proposal = request.Proposal;
            // An HTTP size guard, not a gameplay limit on biological inputs.
            if (ExceedsUntrustedOriginLimits(proposal))
                return Error(400, "origin_request_limits_exceeded");
            var decisions = proposal.TableDecisions;
            var actorId = identity.UserId.ToString("D");
            var campaignId = request.CampaignId.ToString("D");
            if (proposal.Intent != NativeOriginIntent.Mixed ||
                proposal.Method is null || proposal.Contributors is null ||
                proposal.Contributors.Count < 2 || proposal.Contributors.Count > 32 ||
                proposal.Candidates is null || proposal.Manifestations is null ||
                proposal.Candidates.Count > 256 || proposal.Manifestations.Count > 256 ||
                decisions is null || decisions.Count == 0 || decisions.Count > 128 ||
                proposal.ExistingConfiguration is not null ||
                proposal.ExistingEffectiveConfiguration is not null ||
                proposal.ExistingEffectiveConfigurationBasis is not null ||
                proposal.ActiveTemporaryTransformation is not null ||
                (proposal.OtherActiveTemporaryTransformations?.Count ?? 0) != 0 ||
                proposal.TemporaryTransformationPrecedence is not null ||
                (proposal.History?.Count ?? 0) != 0 ||
                proposal.Contributors.Any(source => source is null ||
                    source.Source is null ||
                    source.Source.Kind != NativeOriginSourceKind.Native ||
                    source.ManifestedProfile is not null ||
                    (source.HistoricalSourceIds?.Count ?? 0) != 0) ||
                proposal.Manifestations.Any(manifest => manifest is null ||
                    (manifest.Choices?.Any(choice => choice is null ||
                        choice.CatalogEligibilityEvidenceId is not null) ?? false)) ||
                decisions.Any(decision => decision is null ||
                    decision.Authority is null || decision.Scope is null ||
                    decision.Target is null ||
                    decision.Authority.ActorId != actorId ||
                    decision.Authority.AuthorizationEvidenceId != request.ApprovalEvidenceId ||
                    decision.Scope.Kind != "campaign" ||
                    decision.Scope.Id != campaignId))
                return Error(400, "invalid_approved_mixed_proposal");

            if (HasMalformedOriginNestedInputs(proposal))
                return Error(400, "invalid_approved_mixed_proposal");

            // Character Sheet owns target-character authorization and persistence.
            // This delegated computation checks the DM actor and campaign role
            // independently; it never claims that the given character is owned,
            // currently linked to the campaign, or already committed.
            var scope = new NativeTableDecisionScope("campaign", campaignId);
            var result = new NativeOriginConstructionEngine(catalog).Evaluate(
                new NativeOriginConstructionRequest(proposal, scope,
                    AutoManifestDirectDefaults: false),
                new ScopedDmAuthority(actorId, campaignId,
                    request.ApprovalEvidenceId));
            return Results.Ok(new
            {
                contractVersion = 1,
                rulesetId = catalog.RulesetId,
                fingerprint = catalog.Fingerprint,
                contentChangedSinceRequest = request.Fingerprint is not null &&
                    !string.Equals(request.Fingerprint, catalog.Fingerprint,
                        StringComparison.Ordinal),
                previewOnly = true,
                dmActorId = actorId,
                campaignId,
                characterId = request.CharacterId,
                approvalEvidenceId = request.ApprovalEvidenceId,
                // The actual Rules Core evaluator, not Character Sheet, supplies
                // the source-attributed intrinsic and visual-sense projection.
                // Each projection remains previewOnly until an authoritative
                // Character Sheet commit validates the exact resulting grants.
                intrinsics = NativeOriginApprovedMixedIntrinsicProjector.Project(result),
                // A separate mixed interpreter verifies the exact approved
                // native vision occurrence; direct-only rules remain closed.
                vision = NativeOriginVisionProjector.ProjectApprovedMixed(catalog, result),
                // Additive, read-only interpretations of completely selected
                // native characteristics. They do not grant eligibility or
                // authorize a stored Character Sheet, resource use or rest.
                physiology = NativeOriginPhysiologyProjector.ProjectApprovedMixed(catalog, result),
                movementModes = NativeOriginMovementModeProjector.ProjectApprovedMixed(catalog, result),
                skillProficiencies = NativeOriginSkillProficiencyProjector.ProjectApprovedMixed(catalog, result),
                restSurvival = NativeOriginRestSurvivalProjector.ProjectApprovedMixed(catalog, result),
                passiveEntitlements = NativeOriginPassiveEntitlementProjector.ProjectApprovedMixed(catalog, result),
                tremorsense = NativeOriginTremorsenseProjector.ProjectApprovedMixed(catalog, result),
                darkvision = NativeOriginDarkvisionProjector.ProjectApprovedMixed(catalog, result, request.CharacterLevel),
                innateSpells = NativeOriginInnateSpellProgressionProjector.Project(catalog, result, request.CharacterLevel),
                hitPointProgression = NativeOriginHitPointProgressionProjector.Project(catalog, result, request.CharacterLevel),
                allocation = BiologicalAllocation(catalog, result),
                traitPresentation = NativeOriginTraitPresentation.Project(result),
                result
            });
        });
    }

    /// <summary>
    /// Stateless, delegated direct-Origin ledger bootstrap calculation. The
    /// committed profile is matched against a fresh first-party reconstruction;
    /// a caller-supplied saved profile or character progression is never itself
    /// proof of entitlement. Character Sheet must independently source these
    /// inputs from its committed Origin and character-owned progression.
    /// The response is preview-only and never initializes server-side storage.
    /// </summary>
    public sealed record DirectInnateSpellLedgerBootstrapRequest(
        string RulesetId, string Fingerprint, NativeOriginProposal Proposal,
        NativeOriginProfile CommittedProfile, NativeCharacterRequest Character,
        NativeOriginInnateSpellLedgerState? Ledger = null,
        NativeOriginInnateSpellLedgerCommand? Command = null,
        NativeCharacterRequest? PreviousCharacter = null);

    public static void MapNativeDirectInnateSpellLedgerBootstrap(this RouteGroupBuilder group)
    {
        group.MapPost("/origins/innate-spells/ledger/initialize-preview", (
            DirectInnateSpellLedgerBootstrapRequest request,
            NativeCatalogStore store, HttpContext context) =>
            Evaluate(request, store, context, false));
        group.MapPost("/origins/innate-spells/ledger/transition-preview", (
            DirectInnateSpellLedgerBootstrapRequest request,
            NativeCatalogStore store, HttpContext context) =>
            Evaluate(request, store, context, true));

        static IResult Evaluate(DirectInnateSpellLedgerBootstrapRequest request,
            NativeCatalogStore store, HttpContext context, bool transition)
        {
            context.Response.Headers.CacheControl = "no-store";
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null || request.Proposal is null ||
                request.CommittedProfile is null || request.Character is null ||
                request.Proposal.Method is null ||
                request.RulesetId != catalog.RulesetId ||
                request.Character.RulesetId != catalog.RulesetId)
                return Error(400, "invalid_innate_spell_bootstrap_request");
            if (request.Fingerprint != catalog.Fingerprint ||
                request.Character.Fingerprint != catalog.Fingerprint)
                return Error(409, "ruleset_version_mismatch");

            if (!transition && (request.Ledger is not null || request.Command is not null ||
                    request.PreviousCharacter is not null) ||
                transition && (request.Ledger is null ||
                    (request.Command is null) == (request.PreviousCharacter is null)))
                return Error(400, "invalid_innate_spell_transition_request");

            var proposal = request.Proposal;
            // Only the existing initial, direct first-party construction
            // path is eligible. No historical/manifested parents, DM rulings,
            // independent grants, transformations or revised source evidence.
            if (ExceedsUntrustedOriginLimits(proposal) ||
                HasMalformedOriginNestedInputs(proposal) ||
                proposal.Intent != NativeOriginIntent.Direct ||
                string.IsNullOrWhiteSpace(proposal.Id) ||
                proposal.Id.Length > 200 ||
                proposal.Contributors is not { Count: 0 } ||
                proposal.Candidates is not { Count: 0 } ||
                proposal.Manifestations is null ||
                (proposal.TableDecisions?.Count ?? 0) != 0 ||
                (proposal.History?.Count ?? 0) != 0 ||
                (proposal.Relationships?.Count ?? 0) != 0 ||
                (proposal.Resolutions?.Count ?? 0) != 0 ||
                (proposal.Constraints?.Count ?? 0) != 0 ||
                (proposal.InputRequirements?.Count ?? 0) != 0 ||
                proposal.ProcessCreatureTypeId is not null ||
                proposal.ExistingConfiguration is not null ||
                proposal.ExistingEffectiveConfiguration is not null ||
                proposal.ExistingEffectiveConfigurationBasis is not null ||
                proposal.ActiveTemporaryTransformation is not null ||
                (proposal.OtherActiveTemporaryTransformations?.Count ?? 0) != 0 ||
                proposal.TemporaryTransformationPrecedence is not null ||
                proposal.Manifestations.Any(x => x is null ||
                    x.TableDecisionId is not null ||
                    (x.Choices?.Any(c => c is null ||
                        c.CatalogEligibilityEvidenceId is not null) ?? false)))
                return Error(400, "trusted_direct_origin_required");

            var rebuilt = new NativeOriginFirstPartyChoiceEvaluator(catalog)
                .Evaluate(proposal);
            if (rebuilt.Status != NativeOriginConstructionStatus.Authorized ||
                rebuilt.Profile is null || rebuilt.Issues.Count != 0 ||
                !JsonElement.DeepEquals(
                    JsonSerializer.SerializeToElement(rebuilt.Profile),
                    JsonSerializer.SerializeToElement(request.CommittedProfile)))
                return Error(422, "committed_origin_source_mismatch");

            var character = new NativeCharacterProjector(catalog)
                .Project(request.Character, context.RequestAborted);
            // Innate pools depend on earned Origin grants and total level.
            // Only proficiency-scaled pools need a resolved proficiency bonus
            // (the ledger's native ForCharacter evaluator checks that dependency).
            // Missing class features, HP, AC or spell automation do not invalidate
            // a fixed-use innate grant. Retain malformed selected-option and
            // advancement-history validation, rather than an all-issues gate.
            if (character.Status is not ("resolved" or "partial") ||
                character.Issues.Any(issue => issue.Code is
                    "option-not-native" or "option-occurrence-unresolved" or
                    "class-derived-results-withheld") ||
                !character.Values.TryGetValue("advancement.total-level", out var total) ||
                total.Status != "resolved" || total.Value is not > 0)
                return Error(422, "native_character_projection_unresolved");

            NativeOriginInnateSpellLedgerResult result;
            if (!transition)
                result = NativeOriginInnateSpellResourceLedger.Initialize(catalog, rebuilt, character);
            else if (request.Command is { } command &&
                     command.Kind is NativeOriginInnateSpellLedgerActionKind.SpendFreeCast or
                         NativeOriginInnateSpellLedgerActionKind.ShortRest or
                         NativeOriginInnateSpellLedgerActionKind.LongRest)
                result = NativeOriginInnateSpellResourceLedger.Apply(catalog, rebuilt, character,
                    request.Ledger!, command);
            else if (request.PreviousCharacter is { } previous)
            {
                // Only the same native single-class progression is supported here;
                // do not infer a multiclass history from a stored total level.
                if (previous.Advancements is not { Count: 1 } ||
                    request.Character.Advancements is not { Count: 1 } ||
                    previous.Advancements[0].ClassId != request.Character.Advancements[0].ClassId ||
                    previous.Advancements[0].OccurrenceId != request.Character.Advancements[0].OccurrenceId ||
                    previous.Advancements[0].Level != request.Ledger!.CharacterLevel)
                    return Error(422, "innate_spell_advancement_history_unresolved");
                var previousProjection = new NativeCharacterProjector(catalog)
                    .Project(previous, context.RequestAborted);
                result = NativeOriginInnateSpellResourceLedger.Advance(catalog, rebuilt,
                    previousProjection, character, request.Ledger!, request.Ledger!.Revision);
            }
            else return Error(400, "unsupported_innate_spell_transition");
            if (result.Status != "resolved" || result.State is null)
            {
                // Preserve the established error category while reporting the
                // concrete mechanical dependency. Do not return a rejected
                // candidate state or any arbitrary source/profile payload.
                var reason = result.Status == "insufficient-free-casts"
                    ? "insufficient-free-casts" : result.Reason;
                return Results.Json(new
                {
                    error = "native_innate_spell_bootstrap_unresolved",
                    reason = reason is "insufficient-free-casts" or
                        "spell-ledger-snapshot-mismatch" or "spell-ledger-revision-mismatch" or
                        "spell-ledger-state-invalid" or "spell-ledger-spell-locked" or
                        "spell-ledger-grant-not-selected" or "spell-ledger-free-cast-not-granted" or
                        "spell-ledger-course-changed" or "spell-ledger-capacity-change-requires-policy" or
                        "spell-ledger-level-not-advanced" or "spell-free-use-formula-unresolved" or
                        "spell-ledger-recovery-unresolved" ? reason : "spell-progression-unresolved"
                }, statusCode: 422);
            }

            return Results.Ok(new
            {
                contractVersion = 1,
                rulesetId = catalog.RulesetId,
                fingerprint = catalog.Fingerprint,
                previewOnly = true,
                committedOriginMatched = true,
                result
            });
        }
    }

    private sealed class ScopedDmAuthority(
        string actorId, string campaignId, string approvalEvidenceId)
        : INativeOriginAuthority
    {
        public bool Authorizes(NativeTableRuleDecision decision,
            NativeTableDecisionScope trustedScope) =>
            trustedScope.Kind == "campaign" && trustedScope.Id == campaignId &&
            decision.Scope.Kind == "campaign" && decision.Scope.Id == campaignId &&
            decision.Authority.ActorId == actorId &&
            decision.Authority.AuthorizationEvidenceId == approvalEvidenceId;

        // Mixed choice predicates without authored selected-native eligibility
        // are unresolved; DM authority alone does not manufacture a feat catalog.
        public bool AuthorizesCatalogChoice(
            string catalogId, string optionId, string evidenceId) => false;
    }

    public static void MapNativeOriginPreview(this RouteGroupBuilder group)
    {
        group.MapPost("/origins/preview", (PreviewRequest request,
            NativeCatalogStore store, HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var catalog = store.Snapshot;
            if (catalog is null)
                return Error(503, "native_catalog_unavailable");

            if (request is null || request.Proposal is null ||
                request.Proposal.Method is null ||
                request.Proposal.Contributors is null ||
                request.Proposal.Candidates is null ||
                request.Proposal.Manifestations is null ||
                request.Proposal.Contributors.Any(c => c is null || c.Source is null) ||
                request.Proposal.Candidates.Any(c => c is null ||
                    c.Identity is null || c.SelectionBasis is null) ||
                request.Proposal.Manifestations.Any(m => m is null))
                return Error(400, "invalid_origin_preview_request");
            if (HasMalformedOriginNestedInputs(request.Proposal))
                return Error(400, "invalid_origin_preview_request");
            if (ExceedsUntrustedOriginLimits(request.Proposal))
                return Error(400, "origin_request_limits_exceeded");

            if (!string.Equals(request.RulesetId, catalog.RulesetId,
                    StringComparison.Ordinal))
                return Error(409, "ruleset_identity_mismatch");

            // This is an initial-construction preview, not a way to replay a
            // claimed Authorized profile or execute a post-origination Rite.
            // The engine independently discovers and validates native offers.
            var proposal = request.Proposal;
            if (HasUntrustedOriginState(proposal))
                return Error(400, "trusted_origin_state_required");

            // Only native catalog membership proof is supplied internally.
            // Table authorization always fails; the stateless API will never
            // trust a client-provided choice proof or a DM ruling.
            var result = new NativeOriginFirstPartyChoiceEvaluator(catalog).Evaluate(proposal);
            return Results.Ok(new
            {
                contractVersion = 1,
                rulesetId = catalog.RulesetId,
                fingerprint = catalog.Fingerprint,
                contentChangedSinceRequest = request.Fingerprint is not null &&
                    !string.Equals(request.Fingerprint, catalog.Fingerprint,
                        StringComparison.Ordinal),
                previewOnly = true,
                // Interpretation of the *freshly evaluated* native intrinsic
                // grants only. This is not proof that any caller owns the
                // proposed Origin or that its traits are active on a Sheet.
                intrinsics = NativeOriginIntrinsicProjector.Project(result),
                // Authoritative authored low-light-vision rule, interpreted
                // only from an adjudicated and provenance-matched trait.
                // As with intrinsics, this remains preview-only until the
                // Character Sheet independently verifies committed state.
                vision = NativeOriginVisionProjector.Project(catalog, result),
                physiology = NativeOriginPhysiologyProjector.Project(catalog, result),
                movementModes = NativeOriginMovementModeProjector.Project(catalog, result),
                skillProficiencies = NativeOriginSkillProficiencyProjector.Project(catalog, result),
                restSurvival = NativeOriginRestSurvivalProjector.Project(catalog, result),
                passiveEntitlements = NativeOriginPassiveEntitlementProjector.Project(catalog, result),
                tremorsense = NativeOriginTremorsenseProjector.Project(catalog, result),
                darkvision = NativeOriginDarkvisionProjector.Project(catalog, result, request.CharacterLevel),
                innateSpells = NativeOriginInnateSpellProgressionProjector.Project(catalog, result, request.CharacterLevel),
                hitPointProgression = NativeOriginHitPointProgressionProjector.Project(catalog, result, request.CharacterLevel),
                originHitPointContribution = NativeOriginHitPointProgressionProjector.Describe(catalog, result),
                primaryProjectionCoverage = NativeOriginPrimaryProjectionCoverage.Project(catalog, result),
                allocation = BiologicalAllocation(catalog, result),
                traitPresentation = NativeOriginTraitPresentation.Project(result),
                result
            });
        });
    }

    /// <summary>
    /// Construct previews compile native offers from the proposed assembly;
    /// no client-supplied authority, persisted state or allocation policy enters
    /// the shared construction engine. A modification remains a quotation,
    /// not authorization to change an existing character or debit inventory.
    /// </summary>
    public static void MapNativeConstructPreview(this RouteGroupBuilder group)
    {
        group.MapPost("/origins/construct/preview", (ConstructPreviewRequest request,
            NativeCatalogStore store, HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null || request.Proposal is null ||
                request.Proposal.Method is null ||
                request.Proposal.Contributors is null ||
                request.Proposal.Candidates is null ||
                request.Proposal.Manifestations is null ||
                request.Assembly?.Components is null ||
                HasMalformedOriginNestedInputs(request.Proposal))
                return Error(400, "invalid_construct_preview_request");
            var proposal = request.Proposal;
            var assembly = request.Assembly;
            if (ExceedsUntrustedOriginLimits(proposal) ||
                assembly.Components.Count > 256 ||
                (assembly.PowerConnections?.Count ?? 0) > 4096 ||
                (assembly.UnavailablePowerSourceInstanceIds?.Count ?? 0) > 256 ||
                assembly.Components.Any(c => c is null ||
                    (c.Materials?.Count ?? 0) > 128 ||
                    (c.ConnectedTo?.Count ?? 0) > 256 ||
                    (c.EnhancementIds?.Count ?? 0) > 32 ||
                    (c.Materials?.Values.Any(string.IsNullOrWhiteSpace) ?? false) ||
                    (c.ConnectedTo?.Any(string.IsNullOrWhiteSpace) ?? false) ||
                    (c.EnhancementIds?.Any(string.IsNullOrWhiteSpace) ?? false)) ||
                (assembly.PowerConnections?.Any(c => c is null ||
                    string.IsNullOrWhiteSpace(c.FromInstanceId) ||
                    string.IsNullOrWhiteSpace(c.ToInstanceId)) ?? false) ||
                (assembly.UnavailablePowerSourceInstanceIds?.Any(string.IsNullOrWhiteSpace) ?? false))
                return Error(400, "construct_request_limits_or_shape_invalid");
            if (request.RulesetId != catalog.RulesetId ||
                request.Fingerprint != catalog.Fingerprint)
                return Error(409, "ruleset_version_mismatch");
            if (HasUntrustedOriginState(proposal))
                return Error(400, "trusted_origin_state_required");

            var result = new NativeConstructOriginConstructionService(catalog)
                .Evaluate(new(new(proposal), assembly));
            return Results.Ok(new
            {
                contractVersion = 1,
                rulesetId = catalog.RulesetId,
                fingerprint = catalog.Fingerprint,
                previewOnly = true,
                intrinsics = NativeOriginPrimaryProjectionCoverage.ProjectConstructIntrinsics(result),
                primaryProjectionCoverage = NativeOriginPrimaryProjectionCoverage.ProjectConstruct(catalog, result),
                movementModes = NativeOriginMovementModeProjector.ProjectConstruct(catalog, result),
                traitPresentation = NativeOriginTraitPresentation.Project(result.Origin),
                result
            });
        });
    }

    // The provisional first-party schedule is host-owned. This is a read-only
    // assessment, not a new creation gate for every existing consumer.
    private static NativeOriginAllocationAssessment? BiologicalAllocation(
        NativeCatalogSnapshot catalog, NativeOriginConstructionResult result) =>
        result.EvaluatedProposal.Method is { RuleId: "rule.creature-origination", MethodId: "biological" }
            ? NativeOriginAllocationPreview.AssessInitialPreview(catalog, result,
                NativeOriginFirstPartyBiologicalPricing.Create())
            : null;

    // Shared stateless ingress guard: never accept claimed persisted authority.
    private static bool HasClaimedOriginBaseline(NativeOriginProposal proposal) =>
        proposal.Intent == NativeOriginIntent.Transformation ||
        proposal.ExistingConfiguration is not null ||
        proposal.ExistingEffectiveConfiguration is not null ||
        proposal.ExistingEffectiveConfigurationBasis is not null ||
        proposal.ActiveTemporaryTransformation is not null ||
        (proposal.OtherActiveTemporaryTransformations?.Count ?? 0) != 0 ||
        proposal.TemporaryTransformationPrecedence is not null ||
        (proposal.History?.Count ?? 0) != 0 ||
        proposal.Contributors.Any(contributor =>
            contributor.ManifestedProfile is not null ||
            (contributor.HistoricalSourceIds?.Count ?? 0) != 0);

    // The verified biological route can accept a reference to a stored parent,
    // but never a submitted copy of that parent's grants or history.
    private static bool HasUntrustedOriginState(NativeOriginProposal proposal,
        bool allowVerifiedContributorReferences = false) =>
        HasClaimedOriginBaseline(proposal) ||
        (proposal.TableDecisions?.Count ?? 0) != 0 ||
        (!allowVerifiedContributorReferences && proposal.Contributors.Any(contributor =>
            contributor.Source.Kind == NativeOriginSourceKind.ManifestedProfile)) ||
        (proposal.BiologicalTransmission?.LatentConfigurations?.Any(configuration =>
            configuration?.Choices?.Any(choice => choice is null ||
                choice.CatalogEligibilityEvidenceId is not null) == true) ?? false) ||
        // A scoped table decision cannot be smuggled in through a
        // candidate, resolution, requirement or manifestation.
        proposal.Candidates.Any(candidate =>
            candidate.SelectionBasis.Eligibility == NativeOriginEligibility.DmAuthorized ||
            !string.IsNullOrWhiteSpace(candidate.SelectionBasis.TableDecisionId)) ||
        (proposal.Resolutions?.Any(resolution => resolution?.Basis is null ||
            resolution.Basis.Adjudication == NativeOriginAdjudication.DmAuthorized ||
            !string.IsNullOrWhiteSpace(resolution.Basis.TableDecisionId)) ?? false) ||
        (proposal.Constraints?.Any(constraint =>
            constraint is null ||
            !string.IsNullOrWhiteSpace(constraint.TableDecisionId)) ?? false) ||
        (proposal.InputRequirements?.Any(requirement =>
            requirement is null ||
            !string.IsNullOrWhiteSpace(requirement.TableDecisionId)) ?? false) ||
        proposal.Manifestations.Any(manifest =>
            !string.IsNullOrWhiteSpace(manifest.TableDecisionId) ||
            (manifest.Choices?.Any(choice => choice is null ||
                choice.CatalogEligibilityEvidenceId is not null) ?? false));

    /// <summary>
    /// Validate keys and record members used by discovery and first-party
    /// choice normalization *before* those operations run. Nullable JSON can
    /// violate nonnullable C# record annotations, and dictionary lookups with
    /// a null key would otherwise raise an exception rather than reject input.
    /// The full contract validator still governs gameplay eligibility.
    /// </summary>
    private static bool HasMalformedOriginNestedInputs(NativeOriginProposal proposal) =>
        // A missing relationship record is never an authored disposition.
        // Reject it before normalization and reconciliation can inspect it.
        (proposal.Relationships?.Any(relation => relation is null) ?? false) ||
        (proposal.Contributors?.Any(contributor =>
            contributor is null || contributor.Role is null ||
            contributor.Source is null ||
            string.IsNullOrWhiteSpace(contributor.Id) ||
            string.IsNullOrWhiteSpace(contributor.Source.Id)) ?? false) ||
        (proposal.Candidates?.Any(candidate =>
            candidate is null || candidate.Identity is null ||
            candidate.SelectionBasis is null ||
            string.IsNullOrWhiteSpace(candidate.Id)) ?? false) ||
        (proposal.Manifestations?.Any(manifest =>
            manifest is null || string.IsNullOrWhiteSpace(manifest.Id) ||
            string.IsNullOrWhiteSpace(manifest.CandidateId) ||
            (manifest.Choices?.Any(choice =>
                choice is null || string.IsNullOrWhiteSpace(choice.RequirementId)) ??
                false)) ?? false);

    /// <summary>
    /// Bound the fanout of browser-controlled collections before native
    /// evaluation. These are per-request resource limits, not game mechanics.
    /// </summary>
    private static bool ExceedsUntrustedOriginLimits(NativeOriginProposal proposal) =>
        (proposal.Contributors?.Count ?? 0) > 32 ||
        (proposal.Candidates?.Count ?? 0) > 256 ||
        (proposal.Manifestations?.Count ?? 0) > 256 ||
        (proposal.Relationships?.Count ?? 0) > 128 ||
        (proposal.Resolutions?.Count ?? 0) > 128 ||
        (proposal.Constraints?.Count ?? 0) > 128 ||
        (proposal.InputRequirements?.Count ?? 0) > 128 ||
        (proposal.TableDecisions?.Count ?? 0) > 128 ||
        (proposal.BiologicalTransmission?.CandidateIds?.Count ?? 0) > 256 ||
        (proposal.BiologicalTransmission?.LatentConfigurations?.Count ?? 0) > 256 ||
        (proposal.BiologicalTransmission?.Combinations?.Count ?? 0) > 128 ||
        (proposal.BiologicalTransmission?.LatentConfigurations?.Any(configuration =>
            (configuration?.Choices?.Count ?? 0) > 32 ||
            (configuration?.Choices?.Any(choice =>
                (choice?.SelectedOptionIds?.Count ?? 0) > 32) ?? false)) ?? false) ||
        (proposal.BiologicalTransmission?.Combinations?.Any(combination =>
            (combination?.CandidateIds?.Count ?? 0) > 256) ?? false) ||
        (proposal.Candidates?.Any(candidate => candidate is not null &&
            ((candidate.RequiredChoices?.Count ?? 0) > 32 ||
             (candidate.UnresolvedEvidence?.Count ?? 0) > 128 ||
             (candidate.OfferedParameters?.Count ?? 0) > 128)) ?? false) ||
        (proposal.Manifestations?.Any(manifest => manifest is not null &&
            ((manifest.Choices?.Count ?? 0) > 32 ||
             (manifest.SelectedParameters?.Count ?? 0) > 128 ||
             (manifest.Choices?.Any(choice => choice is not null &&
                 (choice.SelectedOptionIds?.Count ?? 0) > 32) ?? false))) ?? false);

    private static IResult Error(int status, string code) =>
        Results.Json(new { error = code }, statusCode: status);
}
