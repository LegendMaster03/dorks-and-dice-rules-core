using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>
/// Phase 1 source-conservative shape and reference validation. This service never
/// assembles candidates, chooses defaults, applies table rulings, or issues grants.
/// Phase 2 must resolve authoritative definitions, selections and whole-profile
/// dependencies before accepting a profile as mechanically effective.
/// </summary>
public sealed class NativeOriginContractValidator(NativeCatalogSnapshot catalog)
{
    /// <summary>
    /// Resolve a method directly from the selected native rule document. Unknown
    /// methods are not silently treated as banned or as supported native methods.
    /// </summary>
    public NativeOriginMethodDefinition? FindMethod(NativeOriginMethodReference reference)
    {
        if (reference is null || string.IsNullOrWhiteSpace(reference.RuleId) ||
            string.IsNullOrWhiteSpace(reference.MethodId) ||
            !catalog.TryGetById(reference.RuleId, out var entity) ||
            entity?.Category != "rule" ||
            !entity.Definition.TryGetProperty("methodDefinitions", out var definitions) ||
            definitions.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var item in definitions.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                Text(item, "id") != reference.MethodId) continue;
            return new NativeOriginMethodDefinition(reference, Text(item, "name") ?? reference.MethodId,
                Text(item, "specializes"), Text(item, "stage"),
                Bool(item, "createsNewIndividual"), Text(item, "operation"), item.Clone());
        }
        return null;
    }

    public NativeOriginContractReview ReviewProposal(NativeOriginProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        var issues = new List<NativeOriginContractIssue>();
        void Add(string code, string path, NativeOriginIssueSeverity severity, string detail) =>
            issues.Add(new(code, path, severity, detail));

        if (Blank(proposal.Id)) Add("proposal-id-required", "id", NativeOriginIssueSeverity.Invalid,
            "Each proposal requires a stable local identity.");
        if (proposal.Method is null || Blank(proposal.Method.RuleId) || Blank(proposal.Method.MethodId))
            Add("method-reference-required", "method", NativeOriginIssueSeverity.Invalid,
                "A method must have a native rule reference and method ID.");
        else if (FindMethod(proposal.Method) is null)
            Add("method-not-in-native-catalog", "method", NativeOriginIssueSeverity.Unresolved,
                "No selected-native method definition was found. A table-authored method requires explicit adjudication.");

        if (proposal.Contributors is null || proposal.Candidates is null || proposal.Manifestations is null)
        {
            Add("required-collections-missing", "proposal", NativeOriginIssueSeverity.Invalid,
                "Contributors, candidates and manifestations are required; empty lists are valid.");
            return Result(issues);
        }

        var contributors = Index(proposal.Contributors, c => c?.Id, "contributors", Add);
        var candidates = Index(proposal.Candidates, c => c?.Id, "candidates", Add);
        var manifests = Index(proposal.Manifestations, m => m?.Id, "manifestations", Add);
        var decisions = Index(proposal.TableDecisions ?? [], d => d?.Id, "tableDecisions", Add);
        var relations = Index(proposal.Relationships ?? [], r => r?.Id, "relationships", Add);

        foreach (var (id, contributor) in contributors)
        {
            var path = "contributors." + id;
            if (contributor.Role is null || contributor.Source is null ||
                Blank(contributor.Source.Id) ||
                (contributor.Role?.Kind == NativeOriginInputKind.ProcessSpecific &&
                 Blank(contributor.Role.ProcessRoleId)))
                Add("contributor-source-or-role-invalid", path, NativeOriginIssueSeverity.Invalid,
                    "Every input needs a source and a typed role; process-specific roles need an ID.");
            if (contributor.ManifestedProfile is { } previous)
            {
                if (Blank(previous.ProfileId) || previous.InherentGrants is null)
                    Add("nested-current-profile-required", path, NativeOriginIssueSeverity.Invalid,
                        "A nested contributor must identify its current manifested configuration.");
                if (contributor.Source?.Kind != NativeOriginSourceKind.ManifestedProfile)
                    Add("nested-source-mismatch", path, NativeOriginIssueSeverity.Invalid,
                        "A contributed current profile must be attributed to a manifested-profile source.");
            }
        }

        foreach (var (id, candidate) in candidates)
        {
            var path = "candidates." + id;
            if (candidate.Identity?.Occurrence?.Source is null ||
                Blank(candidate.Identity.Occurrence.Source.Id) ||
                Blank(candidate.Identity.Occurrence.OccurrencePath))
                Add("source-occurrence-required", path, NativeOriginIssueSeverity.Invalid,
                    "A candidate needs an exact authored source occurrence, even if identity mapping is unknown.");
            else if (candidate.Identity.MechanicalDefinitionId is null &&
                     candidate.Identity.IntrinsicSlotId is null)
                Add("mechanical-identity-unresolved", path, NativeOriginIssueSeverity.Unresolved,
                    "A complete mechanical identity has not yet been established.");

            if (candidate.ContributorId is not null && !contributors.ContainsKey(candidate.ContributorId))
                Add("unknown-contributor", path, NativeOriginIssueSeverity.Invalid,
                    "Candidate provenance references an unknown contributor.");
            if (candidate.SelectionBasis is null)
                Add("selection-basis-required", path, NativeOriginIssueSeverity.Invalid,
                    "Availability evidence must be separate from an actual grant.");
            else
            {
                if (candidate.SelectionBasis.Eligibility == NativeOriginEligibility.Eligible &&
                    Blank(candidate.SelectionBasis.RuleReference))
                    Add("candidate-rule-evidence-required", path,
                        NativeOriginIssueSeverity.Unresolved,
                        "Claimed eligibility needs an authoritative rule reference.");
                if (candidate.SelectionBasis.Eligibility is NativeOriginEligibility.Unreviewed or
                    NativeOriginEligibility.Unresolved or NativeOriginEligibility.Restricted)
                    Add("candidate-eligibility-unresolved", path, NativeOriginIssueSeverity.Unresolved,
                        "Candidate availability has not been established as an effective rule.");
                if (candidate.SelectionBasis.Eligibility == NativeOriginEligibility.DmAuthorized)
                    RequireDecision(candidate.SelectionBasis.TableDecisionId, path, decisions, Add);
            }
            if (candidate.UnresolvedEvidence?.Any(x => !Blank(x)) == true)
                Add("unresolved-source-evidence", path, NativeOriginIssueSeverity.Unresolved,
                    "Unmodeled authored properties must survive into later evaluation.");

            var choices = Index(candidate.RequiredChoices ?? [], c => c?.Id, path + ".requiredChoices", Add);
            foreach (var (choiceId, req) in choices)
            {
                if (req.Minimum < 0 || req.Maximum < req.Minimum ||
                    req.Occurrence?.Source is null || Blank(req.Occurrence.Source.Id) ||
                    Blank(req.Occurrence.OccurrencePath))
                    Add("choice-schema-invalid", path + "." + choiceId, NativeOriginIssueSeverity.Invalid,
                        "Choice bounds and authored occurrence must be valid.");
                if (req.Timing == NativeOriginChoiceTiming.Unknown)
                    Add("choice-timing-unresolved", path + "." + choiceId, NativeOriginIssueSeverity.Unresolved,
                        "Unspecified timing is not a creation-time entitlement.");
                if (req.FiniteOptions is null && Blank(req.OptionCatalogId) &&
                    req.Timing != NativeOriginChoiceTiming.OnUse)
                    Add("choice-catalog-unresolved", path + "." + choiceId, NativeOriginIssueSeverity.Unresolved,
                        "No authoritative finite menu or catalog selection source was provided.");
            }
        }

        foreach (var (id, manifest) in manifests)
        {
            var path = "manifestations." + id;
            // The construction engine derives grant IDs from manifestation IDs.
            // Reserve the synthetic namespace so an untrusted manifestation
            // cannot collide with a catalog-issued synergy grant identity.
            if (id.StartsWith("synergy:", StringComparison.Ordinal))
                Add("reserved-synergy-manifestation-id", path,
                    NativeOriginIssueSeverity.Invalid,
                    "Manifestation IDs starting with synergy: are reserved for evaluated interactions.");
            if (!candidates.TryGetValue(manifest.CandidateId ?? "", out var candidate))
            {
                Add("manifestation-candidate-missing", path, NativeOriginIssueSeverity.Invalid,
                    "A manifestation must reference an available candidate occurrence.");
                continue;
            }
            if (manifest.TableDecisionId is not null)
                RequireDecision(manifest.TableDecisionId, path, decisions, Add);
            // The candidate-level Index above already reports duplicate or
            // missing authored requirement IDs as Invalid. Rebuild only the
            // first occurrence for further diagnostics: ToDictionary would
            // throw on a malformed duplicate before the Invalid result could
            // be returned. This does not authorize either duplicate choice.
            var requirements = new Dictionary<string, NativeOriginChoiceRequirement>(
                StringComparer.Ordinal);
            foreach (var requirement in candidate.RequiredChoices ?? [])
                if (requirement is not null && !Blank(requirement.Id))
                    requirements.TryAdd(requirement.Id, requirement);
            var selected = Index(manifest.Choices ?? [], c => c?.RequirementId,
                path + ".choices", Add);
            foreach (var (choiceId, choice) in selected)
            {
                if (!requirements.TryGetValue(choiceId, out var req))
                {
                    Add("unexpected-choice", path + "." + choiceId, NativeOriginIssueSeverity.Invalid,
                        "Only a choice authored for the selected candidate may be supplied.");
                    continue;
                }
                if (req.Timing == NativeOriginChoiceTiming.OnUse)
                {
                    Add("on-use-choice-not-persistent", path + "." + choiceId,
                        NativeOriginIssueSeverity.Invalid, "An on-use choice is not a permanent Origin selection.");
                    continue;
                }
                var options = choice.SelectedOptionIds ?? [];
                if (options.Count < req.Minimum || options.Count > req.Maximum ||
                    options.Any(Blank) || options.Distinct(StringComparer.Ordinal).Count() != options.Count ||
                    (req.FiniteOptions is not null &&
                     options.Any(o => !req.FiniteOptions.Contains(o, StringComparer.Ordinal))))
                    Add("choice-selection-invalid", path + "." + choiceId, NativeOriginIssueSeverity.Invalid,
                        "Choice count, distinctness and authored finite options must be respected.");
                if (req.OptionCatalogId is not null && Blank(choice.CatalogEligibilityEvidenceId))
                    Add("choice-catalog-proof-required", path + "." + choiceId,
                        NativeOriginIssueSeverity.Unresolved,
                        "Open catalog selections require independent trusted eligibility evidence.");
            }
            foreach (var (choiceId, req) in requirements)
                if (req.Timing == NativeOriginChoiceTiming.Creation &&
                    req.Minimum > 0 && !selected.ContainsKey(choiceId))
                    Add("choice-incomplete", path + "." + choiceId, NativeOriginIssueSeverity.Incomplete,
                        "A required persistent choice has not been supplied.");
            if (candidate.Identity.Kind == NativeOriginCharacteristicKind.Intrinsic &&
                !manifest.SelectedValue.HasValue)
                Add("intrinsic-value-incomplete", path, NativeOriginIssueSeverity.Incomplete,
                    "An intrinsic manifestation needs an explicit selected value.");
            foreach (var key in manifest.SelectedParameters?.Keys ?? Enumerable.Empty<string>())
                if (candidate.OfferedParameters is null ||
                    !candidate.OfferedParameters.ContainsKey(key))
                    Add("parameter-binding-unresolved", path + "." + key,
                        NativeOriginIssueSeverity.Unresolved,
                        "Selected parameter has no verified authored offer or table-effective binding.");
        }

        foreach (var (id, relation) in relations)
        {
            if (relation.CandidateIds is null || relation.CandidateIds.Count == 0 ||
                relation.CandidateIds.Any(key => !candidates.ContainsKey(key)))
                Add("relationship-evidence-invalid", "relationships." + id,
                    NativeOriginIssueSeverity.Invalid, "Relations must reference exact candidate IDs.");
        }
        var resolutions = Index(proposal.Resolutions ?? [], r => r?.RelationshipId, "resolutions", Add);
        foreach (var (id, resolution) in resolutions)
        {
            if (!relations.ContainsKey(id))
                Add("resolution-relationship-missing", "resolutions." + id,
                    NativeOriginIssueSeverity.Invalid,
                    "A disposition must reference the reviewed relationship.");
            if (resolution.Basis is null)
                Add("resolution-basis-required", "resolutions." + id,
                    NativeOriginIssueSeverity.Invalid, "A disposition needs its own adjudication evidence.");
            else
            {
                if (resolution.Basis.Adjudication == NativeOriginAdjudication.DmAuthorized)
                    RequireDecision(resolution.Basis.TableDecisionId, "resolutions." + id, decisions, Add);
                if (resolution.Basis.Adjudication == NativeOriginAdjudication.Supported &&
                    Blank(resolution.Basis.NativeRuleReference))
                    Add("supported-rule-reference-required", "resolutions." + id,
                        NativeOriginIssueSeverity.Unresolved,
                        "Supported first-party outcomes require a known rule reference.");
                if (resolution.Basis.Adjudication is NativeOriginAdjudication.Unresolved or
                    NativeOriginAdjudication.Conflict ||
                    resolution.Action == NativeOriginResolutionAction.Defer)
                    Add("relationship-unresolved", "resolutions." + id,
                        NativeOriginIssueSeverity.Unresolved, "The proposed relation has no resolved outcome.");
            }
        }
        foreach (var id in relations.Keys)
            if (!resolutions.ContainsKey(id))
                Add("relationship-awaits-decision", "relationships." + id,
                    NativeOriginIssueSeverity.Unresolved,
                    "Relationship evidence alone is not a duplicate, stacking or replacement rule.");

        var requiredInputs = Index(proposal.InputRequirements ?? [], c => c?.Id,
            "inputRequirements", Add);
        foreach (var (id, req) in requiredInputs)
        {
            var path = "inputRequirements." + id;
            if (req.Role is null ||
                (req.Role?.Kind == NativeOriginInputKind.ProcessSpecific &&
                 Blank(req.Role.ProcessRoleId)) ||
                req.MinimumCount < 0 || req.MaximumCount is < 0 ||
                (req.MaximumCount.HasValue && req.MaximumCount.Value < req.MinimumCount))
                Add("input-requirement-invalid", path, NativeOriginIssueSeverity.Invalid,
                    "Process roles and minimum/maximum contributor bounds must be valid.");
            if (!Blank(req.TableDecisionId))
                RequireDecision(req.TableDecisionId, path, decisions, Add);
            else if (Blank(req.NativeRuleReference))
                Add("input-requirement-policy-unresolved", path,
                    NativeOriginIssueSeverity.Unresolved,
                    "Process input requirements need authored native or table-policy evidence.");
        }

        var constraints = Index(proposal.Constraints ?? [], c => c?.Id, "constraints", Add);
        foreach (var (id, constraint) in constraints)
        {
            var path = "constraints." + id;
            var selectors = (constraint.Subjects ?? []).Concat(constraint.Conditions ?? []);
            if (constraint.Subjects is null || constraint.Subjects.Count == 0 ||
                constraint.Conditions is null ||
                selectors.Any(s => s is null ||
                    (Blank(s.CandidateId) && Blank(s.MechanicalDefinitionId) &&
                     Blank(s.IntrinsicSlotId) && Blank(s.SourceId))))
                Add("constraint-selectors-invalid", path, NativeOriginIssueSeverity.Invalid,
                    "Constraints require nonempty subjects and identifiable selectors.");
            foreach (var selector in selectors)
                if (selector?.CandidateId is string key && !candidates.ContainsKey(key))
                    Add("constraint-candidate-missing", path, NativeOriginIssueSeverity.Invalid,
                        "Exact candidate selectors must reference this proposal.");
            if (constraint.Minimum is < 0 || constraint.Maximum is < 0 ||
                (constraint.Minimum.HasValue && constraint.Maximum.HasValue &&
                 constraint.Minimum.Value > constraint.Maximum.Value))
                Add("constraint-cardinality-invalid", path, NativeOriginIssueSeverity.Invalid,
                    "Constraint bounds must be coherent.");
            if (!Blank(constraint.TableDecisionId))
                RequireDecision(constraint.TableDecisionId, path, decisions, Add);
            else if (Blank(constraint.NativeRuleReference))
                Add("constraint-policy-unresolved", path, NativeOriginIssueSeverity.Unresolved,
                    "A constraint requires approved rule or table-policy evidence.");
        }

        foreach (var (id, decision) in decisions)
        {
            if (decision.Authority is null || Blank(decision.Authority.ActorId) ||
                Blank(decision.Authority.AuthorizationEvidenceId) ||
                decision.Scope is null || Blank(decision.Scope.Kind) || Blank(decision.Scope.Id) ||
                decision.Target is null || Blank(decision.Target.Kind) || Blank(decision.Target.Id) ||
                decision.EffectiveOutcome.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
                Add("table-decision-malformed", "tableDecisions." + id,
                    NativeOriginIssueSeverity.Invalid,
                    "A table decision needs an authority reference, scope, target and effective outcome.");
        }
        foreach (var record in proposal.History ?? [])
            if (record is null || Blank(record.Id) || record.Method is null)
                Add("history-event-invalid", "history", NativeOriginIssueSeverity.Invalid,
                    "Historical events require their own identity and method reference.");

        // The existing Origin configuration in a proposal always means the
        // authoritative baseline, including while a separate form is active.
        // This checks representation only; no transition or source eligibility
        // is inferred from the presence of a form.
        if (proposal.ActiveTemporaryTransformation is { } active)
        {
            if (proposal.ExistingConfiguration is null ||
                proposal.ExistingEffectiveConfiguration is null)
                Add("active-proposal-configurations-required", "activeTemporaryTransformation",
                    NativeOriginIssueSeverity.Invalid,
                    "An active-form proposal needs both baseline and effective inputs.");
            CheckActiveTransformation(active, proposal.TableDecisions, null,
                "activeTemporaryTransformation", Add);
        }
        else if (proposal.ExistingEffectiveConfiguration is not null &&
                 (proposal.ExistingConfiguration is null ||
                  !SameConfiguration(proposal.ExistingConfiguration,
                      proposal.ExistingEffectiveConfiguration)) &&
                 proposal.ExistingEffectiveConfigurationBasis is null)
            Add("proposal-effective-without-active-effect",
                "existingEffectiveConfiguration", NativeOriginIssueSeverity.Unresolved,
                "A different effective input needs an identified effect or authored/DM basis.");

        if (proposal.ExistingEffectiveConfigurationBasis is { } effectiveBasis)
            CheckExplicitDecisionBasis(effectiveBasis, proposal.TableDecisions,
                "existingEffectiveConfigurationBasis", Add);

        CheckConcurrentTemporaryTransformations(proposal.ActiveTemporaryTransformation,
            proposal.OtherActiveTemporaryTransformations,
            proposal.TemporaryTransformationPrecedence, proposal.TableDecisions,
            null, "temporaryTransformations", Add);
        return Result(issues);
    }

    /// <summary>
    /// Checks the separation and linkage of effective and historical state.
    /// The caller, not this validator, is responsible for proving entitlement
    /// and granting these mechanics through a trusted construction pipeline.
    /// </summary>
    public NativeOriginContractReview ReviewProfile(NativeOriginProfile profile,
        NativeOriginProposal? proposal = null) =>
        ReviewProfileVerified(profile, proposal, []);

    // An ordinary structural review has no trusted authorization context.
    // Only the construction engine can replay table-authored interactions
    // using decisions already authenticated against the current trusted scope.
    internal NativeOriginContractReview ReviewProfileVerified(
        NativeOriginProfile profile, NativeOriginProposal? proposal,
        IReadOnlyList<NativeTableRuleDecision> verifiedTableSynergies,
        int? verifiedMaxExpressedInstancesPerKind = null,
        IReadOnlySet<string>? suppressedSynergyGrantIds = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var issues = new List<NativeOriginContractIssue>();
        void Add(string code, string path, NativeOriginIssueSeverity severity, string detail) =>
            issues.Add(new(code, path, severity, detail));

        if (Blank(profile.Id) || profile.Underlying is null ||
            profile.Underlying?.InherentGrants is null ||
            profile.Current is null || profile.Current?.InherentGrants is null ||
            profile.IndependentGrants is null || profile.History is null ||
            profile.Adjudication is null)
        {
            Add("profile-required-fields", "profile", NativeOriginIssueSeverity.Invalid,
                "Underlying, effective, independent and historical state must be separate.");
            return Result(issues);
        }

        var baselineGrants = Index(profile.Underlying.InherentGrants,
            g => g?.Id, "underlying.grants", Add);
        var effectiveGrants = Index(profile.Current.InherentGrants,
            g => g?.Id, "current.grants", Add);
        var independent = Index(profile.IndependentGrants,
            g => g?.Id, "independentGrants", Add);

        foreach (var (path, grants) in new[]
            { ("underlying", baselineGrants), ("current", effectiveGrants) })
        {
            foreach (var id in grants.Keys)
                if (independent.ContainsKey(id))
                    Add("duplicate-grant-across-sources", path,
                        NativeOriginIssueSeverity.Invalid,
                        "Inherent and independent grants must have distinct identities.");

            foreach (var group in grants.Values
                .Where(g => g.Identity?.Kind == NativeOriginCharacteristicKind.Intrinsic &&
                            !Blank(g.Identity.IntrinsicSlotId))
                .GroupBy(g => g.Identity.IntrinsicSlotId, StringComparer.Ordinal))
                if (group.Count() > 1)
                    Add("intrinsic-slot-policy-unresolved", path + "." + group.Key,
                        NativeOriginIssueSeverity.Unresolved,
                        "Repeated intrinsic slots need explicit whole-profile reconciliation.");

            foreach (var grant in grants.Values)
            {
                if (Blank(grant.ManifestationId) ||
                    grant.SourceCandidateIds is null || grant.SourceCandidateIds.Count == 0 ||
                    grant.Identity?.Occurrence?.Source is null)
                    Add("grant-provenance-required", path + ".grants." + grant.Id,
                        NativeOriginIssueSeverity.Invalid,
                        "Each inherent grant needs manifestation, candidate and source provenance.");

                // Serialized lineage is traceability, not inheritance authority.
                // Reject contradictory claims even when a profile is read back
                // without the original construction proposal. The exact stored
                // parent revision must still be authenticated by its provider.
                if (grant.InheritedFrom is not { } lineage) continue;
                var priorOffers = new HashSet<string>(StringComparer.Ordinal);
                if (lineage.Count == 0)
                    Add("inherited-lineage-invalid", path + ".grants." + grant.Id,
                        NativeOriginIssueSeverity.Invalid,
                        "An inherited-lineage record may not be empty.");
                foreach (var entry in lineage)
                {
                    var currentId = entry is null ? null :
                        "nested:" + entry.ContributorId + ":" + entry.SourceGrantId;
                    if (entry is null ||
                        Blank(entry.ContributorId) ||
                        Blank(entry.ContributorProfileId) ||
                        Blank(entry.ContributorProfileRevision) ||
                        Blank(entry.SourceGrantId) ||
                        entry.PriorSourceCandidateIds is null ||
                        entry.PriorSourceCandidateIds.Count == 0 ||
                        entry.PriorSourceCandidateIds.Any(Blank) ||
                        entry.PriorSourceCandidateIds.Distinct(StringComparer.Ordinal).Count() !=
                            entry.PriorSourceCandidateIds.Count ||
                        entry.PriorParameterSources?.Any(x =>
                            Blank(x.Key) || Blank(x.Value)) == true ||
                        entry.PriorResourceOwners?.Any(x =>
                            Blank(x.Key) || Blank(x.Value)) == true ||
                        currentId is null || !priorOffers.Add(currentId) ||
                        grant.SourceCandidateIds?.Contains(currentId,
                            StringComparer.Ordinal) != true)
                        Add("inherited-lineage-invalid", path + ".grants." + grant.Id,
                            NativeOriginIssueSeverity.Invalid,
                            "Each inherited record must identify one selected nested offer, " +
                            "its source profile revision, and well-formed prior grant evidence.");
                }
                if (grant.SourceCandidateIds is not null &&
                    grant.SourceCandidateIds.Any(id =>
                        id.StartsWith("nested:", StringComparison.Ordinal) &&
                        !priorOffers.Contains(id)))
                    Add("inherited-lineage-incomplete", path + ".grants." + grant.Id,
                        NativeOriginIssueSeverity.Invalid,
                        "Every selected nested grant must retain its immediate lineage.");
            }
        }

        // Hereditary instance records are not effective grants. Review their
        // immediate source linkage independently so a serialized latent gene
        // cannot invent ancestral evidence or masquerade as a manifest grant.
        var genes = Index(profile.Underlying.BiologicalGenes ?? [],
            gene => gene?.Id, "underlying.biologicalGenes", Add);
        var geneSources = new HashSet<string>(StringComparer.Ordinal);
        foreach (var gene in genes.Values)
        {
            var path = "underlying.biologicalGenes." + gene.Id;
            if (Blank(gene.SourceCandidateId) ||
                !geneSources.Add(gene.SourceCandidateId) ||
                gene.Identity?.Occurrence?.Source is null ||
                Blank(gene.Identity.Occurrence.Source.Id) ||
                Blank(gene.Identity.Occurrence.OccurrencePath) ||
                (gene.Identity.Kind switch
                {
                    NativeOriginCharacteristicKind.Trait =>
                        Blank(gene.Identity.MechanicalDefinitionId),
                    NativeOriginCharacteristicKind.Intrinsic =>
                        Blank(gene.Identity.IntrinsicSlotId),
                    _ => true
                }))
                Add("biological-gene-instance-invalid", path,
                    NativeOriginIssueSeverity.Invalid,
                    "Each inherited instance requires a unique source and canonical characteristic identity.");

            var parent = gene.InheritedFrom;
            if (parent is null)
            {
                if (gene.SourceCandidateId?.StartsWith("nested:",
                    StringComparison.Ordinal) == true)
                    Add("biological-gene-lineage-missing", path,
                        NativeOriginIssueSeverity.Invalid,
                        "A nested inherited instance needs verified immediate parent evidence.");
                continue;
            }

            var expectedId = "nested:" + parent.ContributorId + ":" +
                (parent.SourceWasGrant ? "" : "gene:") + parent.SourceInstanceId;
            if (Blank(parent.ContributorId) ||
                Blank(parent.ContributorProfileId) ||
                Blank(parent.ContributorRevision) ||
                Blank(parent.SourceInstanceId) ||
                gene.SourceCandidateId != expectedId)
                Add("biological-gene-lineage-invalid", path,
                    NativeOriginIssueSeverity.Invalid,
                    "Immediate parent identity, revision and instance ID must match this selected nested offer.");
        }

        var persistent = Index(profile.PersistentInfluences ?? [],
            p => p?.Id, "persistentInfluences", Add);
        foreach (var (id, effect) in persistent)
        {
            if (effect.Source is null || Blank(effect.Source.Id) ||
                Blank(effect.AcquisitionEvidenceId))
                Add("persistent-influence-provenance-required", "persistentInfluences." + id,
                    NativeOriginIssueSeverity.Invalid,
                    "A persistent effect needs its actual source and acquisition provenance.");
            CheckTableAuthorization(effect.Authorization, proposal?.TableDecisions,
                "persistentInfluences." + id, Add);
        }

        // Source entitlements and their present mechanical applicability are
        // separate. In particular, an alternate form does not erase a Class
        // grant, nor does an earned Class grant automatically remain usable.
        var applicabilityIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in profile.IndependentGrantApplicability ?? [])
        {
            if (entry is null || Blank(entry.GrantId) ||
                !applicabilityIds.Add(entry.GrantId))
            {
                Add("independent-applicability-identity-invalid",
                    "independentGrantApplicability", NativeOriginIssueSeverity.Invalid,
                    "Applicability entries must identify each independent grant once.");
                continue;
            }
            var path = "independentGrantApplicability." + entry.GrantId;
            if (!independent.ContainsKey(entry.GrantId) ||
                !Enum.IsDefined(entry.State))
                Add("independent-applicability-reference-invalid", path,
                    NativeOriginIssueSeverity.Invalid,
                    "Applicability must reference an earned grant and a known state.");
            if (entry.State == NativeOriginGrantApplicabilityState.Unresolved)
                Add("independent-grant-applicability-unresolved", path,
                    NativeOriginIssueSeverity.Unresolved,
                    "This independent grant's use in the current form is unresolved.");
            else if (entry.Basis is null)
                Add("independent-grant-applicability-unevidenced", path,
                    NativeOriginIssueSeverity.Unresolved,
                    "A claimed active or suppressed state needs an authored or DM basis.");
            if (entry.Basis is { } basis)
                CheckExplicitDecisionBasis(basis, proposal?.TableDecisions, path, Add);
        }

        if (profile.ActiveTemporaryTransformation is { } active)
        {
            CheckActiveTransformation(active, proposal?.TableDecisions, persistent,
                "activeTemporaryTransformation", Add);
            foreach (var id in active.EffectiveFormGrantIds ?? [])
                if (!effectiveGrants.ContainsKey(id))
                    Add("active-form-grant-missing", "activeTemporaryTransformation",
                        NativeOriginIssueSeverity.Invalid,
                        "A form grant reference must identify an effective inherent grant.");
        }
        else if (!SameConfiguration(profile.Underlying, profile.Current) &&
                 profile.EffectiveConfigurationBasis is null)
            Add("effective-state-without-active-effect", "current",
                NativeOriginIssueSeverity.Unresolved,
                "Differing effective Species/Ancestry requires an active effect or authored/DM basis.");

        if (profile.EffectiveConfigurationBasis is { } effectiveBasis)
            CheckExplicitDecisionBasis(effectiveBasis, proposal?.TableDecisions,
                "effectiveConfigurationBasis", Add);
        CheckConcurrentTemporaryTransformations(profile.ActiveTemporaryTransformation,
            profile.OtherActiveTemporaryTransformations,
            profile.TemporaryTransformationPrecedence, proposal?.TableDecisions,
            persistent, "temporaryTransformations", Add);

        // A form's effective grants may come from a different authored source.
        // The baseline proposal never supplies implicit permissions for those grants.
        // Only validate proposal-level grant origins against the underlying state.
        Dictionary<string, NativeOriginCandidate>? candidates = null;
        Dictionary<string, NativeOriginManifestation>? manifestations = null;
        if (proposal is not null)
        {
            if (profile.ProposalId != proposal.Id)
                Add("profile-proposal-mismatch", "proposalId",
                    NativeOriginIssueSeverity.Invalid,
                    "Profile provenance must identify its construction proposal.");
            candidates = (proposal.Candidates ?? [])
                .Where(c => c is not null && !Blank(c.Id))
                .GroupBy(c => c.Id, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            manifestations = (proposal.Manifestations ?? [])
                .Where(m => m is not null && !Blank(m.Id))
                .GroupBy(m => m.Id, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        }
        // A derived grant is not a new player manifestation. Replay selected
        // inherited expressions and ordinary effective-grant interactions from
        // the final genotype and direct grants. Full ordered input provenance
        // must agree with serialized proof; review does not issue entitlement.
        Dictionary<string, NativeOriginEffectiveGrant>? expectedSynergies = null;
        if (proposal is not null)
        {
            var evaluator = new NativeOriginSynergyEvaluator(catalog);
            var direct = baselineGrants.Values.Where(x => x.Synergy is null).ToArray();
            IReadOnlyList<NativeOriginEffectiveGrant> inheritedExpressions = [];
            if (proposal.BiologicalTransmission?.Combinations is { Count: > 0 })
            {
                // Replay only against the profile genotype, never against raw
                // contributor offers. The engine has already authenticated the
                // source instances and the exact scoped table decisions.
                var limit = verifiedMaxExpressedInstancesPerKind;
                if (limit is null && catalog.TryGetById("rule.creature-origination",
                        out var originRule) &&
                    originRule is not null &&
                    originRule.Definition.TryGetProperty("biologicalTransmission",
                        out var transmissionPolicy) &&
                    transmissionPolicy.ValueKind == JsonValueKind.Object &&
                    transmissionPolicy.TryGetProperty("maxExpressedInstancesPerKind",
                        out var authoredLimit) &&
                    authoredLimit.ValueKind == JsonValueKind.Number &&
                    authoredLimit.TryGetInt32(out var parsedLimit))
                    limit = parsedLimit;
                if (limit is > 0)
                {
                    var (combinations, consumed, _) = evaluator.EvaluateInherited(
                        proposal, genes.Values.ToArray(), direct, limit.Value,
                        verifiedTableSynergies);
                    inheritedExpressions = combinations;
                    if (direct.Any(x => x.SourceCandidateIds.Any(consumed.Contains)))
                        Add("inherited-combination-unreplaced", "underlying.grants",
                            NativeOriginIssueSeverity.Invalid,
                            "Consumed gene expressions must not remain as simultaneous grants.");
                }
                else
                    Add("inherited-combination-capacity-unavailable",
                        "underlying.biologicalGenes", NativeOriginIssueSeverity.Unresolved,
                        "A positive authored expression limit is required to review combinations.");
            }
            var (ordinary, _) = evaluator.Evaluate(proposal,
                direct.Concat(inheritedExpressions.Where(x =>
                    suppressedSynergyGrantIds?.Contains(x.Id) != true)).ToArray(),
                verifiedTableSynergies);
            var recomputed = inheritedExpressions.Concat(ordinary).Where(x =>
                suppressedSynergyGrantIds?.Contains(x.Id) != true).ToArray();
            expectedSynergies = recomputed.ToDictionary(x => x.Id, StringComparer.Ordinal);
            foreach (var derived in recomputed)
                if (!baselineGrants.ContainsKey(derived.Id))
                    Add("synergy-grant-missing", "underlying.grants." + derived.Id,
                        NativeOriginIssueSeverity.Invalid,
                        "An effective catalog-authored interaction was omitted.");
        }

        // A serialized source-bound choice is not proof of a valid inherited
        // modifier. Recompute only canonical trait-choice dependencies against
        // the exact construction proposal and compare their selected values and
        // contributing source evidence. An unrelated global ability score or a
        // forged field provenance cannot replace the owning aptitude grant.
        if (proposal is not null)
        {
            var boundChoices = baselineGrants.Values.Where(grant =>
                grant.Identity.MechanicalDefinitionId is { } id &&
                catalog.TryGetById(id, out var definition) &&
                definition is not null && NativeTraitDefinitionCatalog.IsOriginTrait(definition) &&
                definition.Definition.TryGetProperty("trait", out var trait) &&
                trait.ValueKind == JsonValueKind.Object &&
                trait.TryGetProperty("originBindings", out var definitions) &&
                definitions.ValueKind == JsonValueKind.Object &&
                definitions.EnumerateObject().Any(binding =>
                    Text(binding.Value, "lookup") == "manifested-trait-choice"))
                .ToArray();
            if (boundChoices.Length > 0)
            {
                var (rebuilt, _) = NativeOriginDependentBinder.Bind(
                    catalog, proposal, baselineGrants.Values.ToArray());
                var computed = rebuilt.ToDictionary(g => g.Id, StringComparer.Ordinal);
                foreach (var dependent in boundChoices)
                {
                    var path = "underlying.grants." + dependent.Id;
                    if (!computed.TryGetValue(dependent.Id, out var expected) ||
                        expected.Parameters is null || expected.ParameterSources is null ||
                        expected.Identity.MechanicalDefinitionId is not { } id ||
                        !catalog.TryGetById(id, out var definition) ||
                        definition is null ||
                        !definition.Definition.TryGetProperty("trait", out var trait) ||
                        !trait.TryGetProperty("originBindings", out var definitions) ||
                        definitions.EnumerateObject().Where(binding =>
                            Text(binding.Value, "lookup") == "manifested-trait-choice")
                            .Any(binding =>
                                dependent.Parameters?.TryGetValue(binding.Name,
                                    out var actualValue) != true ||
                                expected.Parameters.TryGetValue(binding.Name,
                                    out var expectedValue) != true ||
                                !JsonElement.DeepEquals(actualValue, expectedValue) ||
                                dependent.ParameterSources?.TryGetValue(binding.Name,
                                    out var actualSource) != true ||
                                expected.ParameterSources.TryGetValue(binding.Name,
                                    out var expectedSource) != true ||
                                actualSource != expectedSource))
                        Add("profile-trait-choice-binding-invalid", path,
                            NativeOriginIssueSeverity.Invalid,
                            "Bound trait-choice parameters and contributor evidence must match the selected native aptitude.");
                }
            }
        }

        // Native spellcasting and other intrinsic-derived parameters are
        // selected source-bound effects, not arbitrary saved character fields.
        // Rebuild against the exact proposal to reject a changed or missing
        // parameter when its manifested owner is present. Historical nested
        // grants without a current owner remain subject to authenticated
        // parent-profile revision validation at the trust boundary.
        if (proposal is not null)
        {
            var boundIntrinsics = baselineGrants.Values.Where(grant =>
                grant.Identity.MechanicalDefinitionId is { } id &&
                catalog.TryGetById(id, out var definition) &&
                definition is not null && NativeTraitDefinitionCatalog.IsOriginTrait(definition) &&
                definition.Definition.TryGetProperty("trait", out var trait) &&
                trait.ValueKind == JsonValueKind.Object &&
                trait.TryGetProperty("originBindings", out var bindings) &&
                bindings.ValueKind == JsonValueKind.Object &&
                bindings.EnumerateObject().Any(binding =>
                    Text(binding.Value, "lookup") == "manifested-intrinsic"))
                .ToArray();
            if (boundIntrinsics.Length > 0)
            {
                var (rebuilt, _) = NativeOriginDependentBinder.Bind(
                    catalog, proposal, baselineGrants.Values.ToArray());
                var computed = rebuilt.ToDictionary(g => g.Id, StringComparer.Ordinal);
                foreach (var dependent in boundIntrinsics)
                {
                    var path = "underlying.grants." + dependent.Id;
                    if (!computed.TryGetValue(dependent.Id, out var expected) ||
                        expected.Parameters is null ||
                        dependent.Identity.MechanicalDefinitionId is not { } id ||
                        !catalog.TryGetById(id, out var definition) ||
                        definition is null ||
                        !definition.Definition.TryGetProperty("trait", out var trait) ||
                        !trait.TryGetProperty("originBindings", out var bindings) ||
                        bindings.EnumerateObject()
                            .Where(binding => Text(binding.Value, "lookup") ==
                                "manifested-intrinsic")
                            .Any(binding =>
                                dependent.Parameters?.TryGetValue(binding.Name,
                                    out var actualValue) != true ||
                                expected.Parameters.TryGetValue(binding.Name,
                                    out var expectedValue) != true ||
                                !JsonElement.DeepEquals(actualValue, expectedValue)))
                        Add("profile-intrinsic-binding-invalid", path,
                            NativeOriginIssueSeverity.Invalid,
                            "Bound intrinsic parameters must match the original selected native source choice.");
                }
            }
        }

        // Serialized resource-owner links are derived results, not trusted
        // assertions. An inherited Strike can spend an existing pool only if
        // both canonical native definitions and source evidence support it.
        foreach (var dependent in baselineGrants.Values)
        {
            var definitionId = dependent.Identity.MechanicalDefinitionId;
            if (definitionId is null ||
                !catalog.TryGetById(definitionId, out var definition) ||
                definition is null || !NativeTraitDefinitionCatalog.IsOriginTrait(definition) ||
                !definition.Definition.TryGetProperty("trait", out var authored) ||
                authored.ValueKind != JsonValueKind.Object ||
                !authored.TryGetProperty("sharedUsesFromTrait", out _))
                continue;
            if (dependent.ResourceOwners is not { Count: > 0 })
                Add("profile-resource-owner-required",
                    "underlying.grants." + dependent.Id + ".resourceOwners",
                    NativeOriginIssueSeverity.Invalid,
                    "A trait that spends another trait's uses must retain its verified owner link.");
        }
        foreach (var dependent in baselineGrants.Values.Where(g =>
            g.ResourceOwners is { Count: > 0 }))
        {
            var path = "underlying.grants." + dependent.Id + ".resourceOwners";
            if (dependent.ResourceOwners!.Count != 1 ||
                !dependent.ResourceOwners.TryGetValue("uses", out var ownerId) ||
                ownerId == dependent.Id ||
                !baselineGrants.TryGetValue(ownerId, out var owner) ||
                dependent.Identity.MechanicalDefinitionId is not { } dependentId ||
                !catalog.TryGetById(dependentId, out var traitDefinition) ||
                traitDefinition is null || !NativeTraitDefinitionCatalog.IsOriginTrait(traitDefinition) ||
                !traitDefinition.Definition.TryGetProperty("trait", out var authoredDependent) ||
                authoredDependent.ValueKind != JsonValueKind.Object ||
                Text(authoredDependent, "sharedUsesFromTrait") is not { } requiredId ||
                !authoredDependent.TryGetProperty("extraUsesGranted", out var authoredExtra) ||
                authoredExtra.ValueKind != JsonValueKind.False ||
                dependent.EffectiveValue is not { ValueKind: JsonValueKind.Object } dependentValue ||
                Text(dependentValue, "sharedUsesFromTrait") != requiredId ||
                Text(dependentValue, "id") != Text(authoredDependent, "id") ||
                !dependentValue.TryGetProperty("extraUsesGranted", out var effectiveExtra) ||
                effectiveExtra.ValueKind != JsonValueKind.False ||
                dependentValue.TryGetProperty("uses", out _) ||
                owner.EffectiveValue is not { ValueKind: JsonValueKind.Object } ownerValue ||
                Text(ownerValue, "id") != requiredId ||
                dependent.Identity.Occurrence.Source != owner.Identity.Occurrence.Source ||
                owner.Identity.MechanicalDefinitionId is not { } ownerDefinitionId ||
                !catalog.TryGetById(ownerDefinitionId, out var ownerDefinition) ||
                ownerDefinition is null || !NativeTraitDefinitionCatalog.IsOriginTrait(ownerDefinition) ||
                !ownerDefinition.Definition.TryGetProperty("trait", out var authoredOwner) ||
                authoredOwner.ValueKind != JsonValueKind.Object ||
                !authoredOwner.TryGetProperty("uses", out var canonicalPool) ||
                !ownerValue.TryGetProperty("uses", out var currentPool) ||
                !JsonElement.DeepEquals(canonicalPool, currentPool))
            {
                Add("profile-resource-owner-invalid", path,
                    NativeOriginIssueSeverity.Invalid,
                    "Shared-use references must identify one selected canonical native resource owner.");
                continue;
            }

            if (candidates is not null)
            {
                var dependentOffers = dependent.SourceCandidateIds.Where(candidates.ContainsKey)
                    .Select(id => candidates[id]).ToArray();
                var ownerOffers = owner.SourceCandidateIds.Where(candidates.ContainsKey)
                    .Select(id => candidates[id]).ToArray();
                if (dependentOffers.Length != dependent.SourceCandidateIds.Count ||
                    ownerOffers.Length != owner.SourceCandidateIds.Count ||
                    !dependentOffers.Any(d => ownerOffers.Any(o =>
                        d.ContributorId is not null
                            ? d.ContributorId == o.ContributorId
                            : o.ContributorId is null &&
                              d.Identity.Occurrence.Source == o.Identity.Occurrence.Source)))
                    Add("profile-resource-contributor-mismatch", path,
                        NativeOriginIssueSeverity.Invalid,
                        "Shared-use links must remain within one verified contributing lineage.");
            }
        }
        foreach (var grant in baselineGrants.Values)
        {
            var path = "underlying.grants." + grant.Id;
            CheckTableAuthorization(grant.Authorization, proposal?.TableDecisions, path, Add);

            if (grant.Synergy is not null)
            {
                if (grant.Identity.Kind != NativeOriginCharacteristicKind.Trait ||
                    grant.Synergy.Inputs is null ||
                    grant.Synergy.Inputs.Count +
                        (grant.Synergy.InheritedInputs?.Count ?? 0) < 2 ||
                    grant.Synergy.InheritedInputs is { Count: > 0 } &&
                        grant.Synergy.Inputs.Count > 0 ||
                    expectedSynergies is not null &&
                    (!expectedSynergies.TryGetValue(grant.Id, out var expected) ||
                     JsonSerializer.Serialize(expected) != JsonSerializer.Serialize(grant)))
                    Add("synergy-provenance-invalid", path,
                        NativeOriginIssueSeverity.Invalid,
                        "A derived grant must exactly match catalog-authored effective inputs.");
                // Authored synergies do not fabricate proposal manifestations.
                // Do not interpret their source candidate IDs as new selections.
                continue;
            }

            if (manifestations is not null)
            {
                if (!manifestations.TryGetValue(grant.ManifestationId ?? "", out var selected))
                    Add("unknown-manifestation-grant", path, NativeOriginIssueSeverity.Invalid,
                        "A baseline grant must derive from an explicitly selected manifestation.");
                else
                {
                    if (grant.SourceCandidateIds is null ||
                        !grant.SourceCandidateIds.Contains(selected.CandidateId, StringComparer.Ordinal))
                        Add("grant-selected-offer-mismatch", path, NativeOriginIssueSeverity.Invalid,
                            "The selected offer must occur in the grant's provenance.");
                    if (candidates is not null &&
                        candidates.TryGetValue(selected.CandidateId, out var offered) &&
                        grant.Identity != offered.Identity)
                        Add("grant-definition-mismatch", path, NativeOriginIssueSeverity.Invalid,
                            "Grant identity must match the selected authored occurrence.");
                }
            }
            if (candidates is not null && grant.SourceCandidateIds is not null)
                foreach (var candidateId in grant.SourceCandidateIds)
                    if (!candidates.ContainsKey(candidateId))
                        Add("unknown-grant-offer", path, NativeOriginIssueSeverity.Invalid,
                            "Grant provenance must identify actual candidates.");

        }
        foreach (var group in baselineGrants.Values.Where(g => !Blank(g.ManifestationId))
            .GroupBy(g => g.ManifestationId, StringComparer.Ordinal))
            if (group.Count() > 1)
                Add("manifestation-repeat-unresolved", "underlying.grants",
                    NativeOriginIssueSeverity.Unresolved,
                    "Multiple grants from one manifestation need an authored rule.");

        // Effective-form grants may also carry scoped DM rulings, but the
        // baseline's candidate selection is not the correct proof for them.
        if (profile.ActiveTemporaryTransformation is not null)
            foreach (var grant in effectiveGrants.Values)
                CheckTableAuthorization(grant.Authorization, proposal?.TableDecisions,
                    "current.grants." + grant.Id, Add);

        var historyIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var ev in profile.History)
        {
            if (ev is null || Blank(ev.Id) || !historyIds.Add(ev.Id) || ev.Method is null ||
                ev.ContributorIds is null)
                Add("history-event-invalid", "history", NativeOriginIssueSeverity.Invalid,
                    "Each event needs a unique ID, method and contributor list.");
            else if (ev.Stage == NativeOriginEventStage.Completed &&
                     ev.ReplacesConfiguration && ev.PreviousConfiguration is null)
                Add("replacement-history-incomplete", "history." + ev.Id,
                    NativeOriginIssueSeverity.Incomplete,
                    "A permanent replacement must retain its prior baseline as history.");
        }
        if (profile.Adjudication.Adjudication == NativeOriginAdjudication.DmAuthorized)
        {
            if (Blank(profile.Adjudication.TableDecisionId))
                Add("profile-dm-decision-required", "adjudication", NativeOriginIssueSeverity.Invalid,
                    "A DM-authorized result needs a scoped table-decision ID.");
            else if (proposal?.TableDecisions?.Any(d =>
                d.Id == profile.Adjudication.TableDecisionId) != true)
                Add("profile-dm-decision-unverified", "adjudication",
                    NativeOriginIssueSeverity.Unresolved,
                    "A claimed table ruling must reference an explicit scoped decision.");
        }
        if (profile.Adjudication.Adjudication == NativeOriginAdjudication.Unresolved)
            Add("profile-outcome-unresolved", "adjudication",
                NativeOriginIssueSeverity.Unresolved, "No supported or table-effective outcome is established.");
        if (profile.Adjudication.Adjudication == NativeOriginAdjudication.Conflict)
            Add("profile-outcome-conflict", "adjudication",
                NativeOriginIssueSeverity.Conflict, "The recorded outcome is conflicting.");
        // No effect/trait precedence, agency, transition or reversion is executed.
        return Result(issues);
    }

    /// <summary>
    /// Exact state comparison is appropriate only with no active substitution:
    /// a non-form persistent condition may grant independent benefits without
    /// changing the inherent Species/Ancestry configuration.
    /// </summary>
    internal static bool SameConfiguration(
        NativeOriginCurrentConfiguration underlying,
        NativeOriginCurrentConfiguration effective)
    {
        // Snapshot IDs and grant collection order are not mechanical differences.
        // Grant identity, source attribution, parameters and selections are.
        var baseline = underlying with
        {
            ProfileId = null,
            InherentGrants = underlying.InherentGrants
                .OrderBy(g => g.Id, StringComparer.Ordinal).ToArray()
        };
        var active = effective with
        {
            ProfileId = null,
            InherentGrants = effective.InherentGrants
                .OrderBy(g => g.Id, StringComparer.Ordinal).ToArray()
        };
        return JsonElement.DeepEquals(JsonSerializer.SerializeToElement(baseline),
            JsonSerializer.SerializeToElement(active));
    }

    private static void CheckActiveTransformation(
        NativeOriginActiveTemporaryTransformation active,
        IReadOnlyList<NativeTableRuleDecision>? tableDecisions,
        IReadOnlyDictionary<string, NativeOriginPersistentInfluence>? persistent,
        string path, Action<string, string, NativeOriginIssueSeverity, string> add)
    {
        if (Blank(active.Id) || Blank(active.FormId) || active.EffectSource is null ||
            Blank(active.EffectSource?.Id) || Blank(active.ActivationEvidenceId))
            add("active-form-provenance-required", path, NativeOriginIssueSeverity.Invalid,
                "An active form needs a form ID, source and activation evidence.");
        if (!Blank(active.PersistentInfluenceId) && persistent is not null &&
            !persistent.ContainsKey(active.PersistentInfluenceId!))
            add("active-form-influence-missing", path, NativeOriginIssueSeverity.Invalid,
                "A referenced persistent influence must exist on this profile.");
        if (active.EffectiveFormGrantIds is { } ids &&
            (ids.Any(Blank) || ids.Distinct(StringComparer.Ordinal).Count() != ids.Count))
            add("active-form-grant-ids-invalid", path, NativeOriginIssueSeverity.Invalid,
                "Form grant identities must be nonempty and unique.");
        CheckTableAuthorization(active.Authorization, tableDecisions, path, add);
    }

    /// <summary>
    /// More than one active form has no implicit winner. The selected active
    /// record identifies the claimed effective source, but only explicit policy
    /// evidence or a scoped ruling can resolve interactions. No rule is executed.
    /// </summary>
    private static void CheckConcurrentTemporaryTransformations(
        NativeOriginActiveTemporaryTransformation? selected,
        IReadOnlyList<NativeOriginActiveTemporaryTransformation>? others,
        NativeOriginDecisionBasis? precedence,
        IReadOnlyList<NativeTableRuleDecision>? tableDecisions,
        IReadOnlyDictionary<string, NativeOriginPersistentInfluence>? persistent,
        string path, Action<string, string, NativeOriginIssueSeverity, string> add)
    {
        if (others is null || others.Count == 0)
        {
            if (precedence is not null)
                CheckExplicitDecisionBasis(precedence, tableDecisions,
                    path + ".precedence", add);
            return;
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (selected is not null && !string.IsNullOrWhiteSpace(selected.Id))
            ids.Add(selected.Id);
        foreach (var other in others)
        {
            if (other is null)
            {
                add("temporary-form-record-invalid", path, NativeOriginIssueSeverity.Invalid,
                    "Every active transformation must identify its provenance.");
                continue;
            }

            CheckActiveTransformation(other, tableDecisions, persistent,
                path + "." + (other.Id ?? ""), add);
            if (!string.IsNullOrWhiteSpace(other.Id) && !ids.Add(other.Id))
                add("temporary-form-duplicate-id", path, NativeOriginIssueSeverity.Invalid,
                    "Simultaneously active transformation identities must be distinct.");
        }

        if (selected is null)
            add("effective-form-unselected", path, NativeOriginIssueSeverity.Unresolved,
                "No effective form is identified among competing active effects.");

        if (precedence is null)
            add("temporary-form-precedence-unresolved", path,
                NativeOriginIssueSeverity.Unresolved,
                "Concurrent effects require authored precedence or an explicit scoped DM decision.");
        else
            CheckExplicitDecisionBasis(precedence, tableDecisions,
                path + ".precedence", add);
    }

    /// <summary>
    /// A supplied decision can describe a source-specific modifier, form
    /// precedence or restoration ruling. Its source/DM reference is structural
    /// evidence, not trusted proof of authorization or correctness.
    /// </summary>
    private static void CheckExplicitDecisionBasis(
        NativeOriginDecisionBasis basis,
        IReadOnlyList<NativeTableRuleDecision>? tableDecisions,
        string path, Action<string, string, NativeOriginIssueSeverity, string> add)
    {
        switch (basis.Adjudication)
        {
            case NativeOriginAdjudication.Supported:
                if (string.IsNullOrWhiteSpace(basis.NativeRuleReference))
                    add("effective-rule-reference-required", path,
                        NativeOriginIssueSeverity.Unresolved,
                        "A supported resolution needs an authored rule reference.");
                break;
            case NativeOriginAdjudication.DmAuthorized:
                CheckTableAuthorization(basis, tableDecisions, path, add);
                break;
            case NativeOriginAdjudication.Unresolved:
                add("effective-precedence-unresolved", path,
                    NativeOriginIssueSeverity.Unresolved,
                    "The recorded effect interaction has not been resolved.");
                break;
            case NativeOriginAdjudication.Conflict:
                add("effective-precedence-conflict", path,
                    NativeOriginIssueSeverity.Conflict,
                    "The authored effect interaction is recorded as conflicting.");
                break;
        }
    }

    private static void CheckTableAuthorization(
        NativeOriginDecisionBasis? basis,
        IReadOnlyList<NativeTableRuleDecision>? decisions,
        string path, Action<string, string, NativeOriginIssueSeverity, string> add)
    {
        if (basis?.Adjudication != NativeOriginAdjudication.DmAuthorized) return;
        if (Blank(basis.TableDecisionId) ||
            decisions?.Any(d => d.Id == basis.TableDecisionId) != true)
            add("table-decision-unverified", path, NativeOriginIssueSeverity.Unresolved,
                "An explicit scoped table ruling must accompany the claimed DM authority.");
    }

    private static Dictionary<string, T> Index<T>(IEnumerable<T> entries, Func<T, string?> getId,
        string path, Action<string, string, NativeOriginIssueSeverity, string> add) where T : class
    {
        var indexed = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            var id = entry is null ? null : getId(entry);
            if (id is null || Blank(id) || !indexed.TryAdd(id, entry!))
                add("duplicate-or-missing-id", path, NativeOriginIssueSeverity.Invalid,
                    "Occurrence IDs must be present and unique within their collection.");
        }
        return indexed;
    }

    private static void RequireDecision(string? id, string path,
        IReadOnlyDictionary<string, NativeTableRuleDecision> decisions,
        Action<string, string, NativeOriginIssueSeverity, string> add)
    {
        if (id is null || Blank(id) || !decisions.ContainsKey(id))
            add("table-decision-required", path, NativeOriginIssueSeverity.Invalid,
                "An explicit DM/table disposition must reference a recorded scoped decision.");
    }

    private static NativeOriginContractReview Result(List<NativeOriginContractIssue> issues)
    {
        var status = issues.Any(i => i.Severity == NativeOriginIssueSeverity.Invalid)
            ? NativeOriginReviewStatus.Invalid
            : issues.Any(i => i.Severity == NativeOriginIssueSeverity.Conflict)
                ? NativeOriginReviewStatus.Conflicting
                : issues.Any(i => i.Severity == NativeOriginIssueSeverity.Unresolved)
                    ? NativeOriginReviewStatus.Unresolved
                    : issues.Any(i => i.Severity == NativeOriginIssueSeverity.Incomplete)
                        ? NativeOriginReviewStatus.Incomplete
                        : NativeOriginReviewStatus.StructurallyConsistent;
        return new(status, issues);
    }

    private static bool Blank(string? value) => string.IsNullOrWhiteSpace(value);
    private static string? Text(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;
    private static bool? Bool(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) ? v.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null
        } : null;
}
