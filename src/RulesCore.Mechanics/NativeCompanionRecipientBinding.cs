using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Internal, read-only composition over owner-loaded evidence. It does
/// not receive public grant requests, authorize activity, or persist state.</summary>
internal sealed record NativeCompanionBoundProjection(string Status,
    NativeEffectiveCreatureProjection? Creature = null,
    NativeRecipientGrantResolution? Grants = null,
    IReadOnlyList<NativeCompanionEntitlement>? Entitlements = null);

// An explicit owner-held selection of one concrete relationship for one
// authored grant occurrence. Multiple recipients require distinct grants.
public sealed record NativeCompanionRecipientSelection(NativeRecipientGrantIdentity Grant, string RelationshipId);

public sealed record NativeCompanionRosterProjection(string Status,
    IReadOnlyDictionary<string, NativeEffectiveCreatureProjection>? Creatures = null,
    NativeRecipientGrantResolution? Grants = null,
    IReadOnlyList<NativeCompanionEntitlement>? Entitlements = null);

// Existing owner supplies the entire current roster including dismissed
// individuals, not only the selected creature. These contracts are for
// in-process service composition, not an HTTP request body.
public sealed record NativeCompanionRosterScope(Guid OwnerId, Guid CharacterId,
    string RulesetId, string Fingerprint, long CharacterRevision, long RelationshipRevision);

public sealed record NativeCompanionRosterEvidence(NativeCompanionRosterScope Scope,
    NativeCompanionRelationshipState Relationships,
    IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> ClassAcquisitions,
    IReadOnlyList<NativeCompanionCapacityGrant> CapacityGrants,
    IReadOnlyList<NativeCompanionIndividualEvidence> Individuals,
    IReadOnlyList<NativeCompanionRecipientSelection>? Selections = null,
    NativeRestoredRecipientFeats? RestoredFeats = null);

public interface INativeCompanionRosterReadAuthority
{
    // Independently verify authenticated owner, complete current class/feat
    // receipt restoration, relationship/individual state and revisions,
    // capacity and selections. Return null if any owner is unavailable.
    NativeCompanionRosterEvidence? Load(NativeCompanionRosterScope scope);
}

public sealed record NativeCompanionOwnerRosterProjection(string Status,
    NativeCompanionRosterScope? Scope = null, NativeCompanionRelationshipState? Relationships = null,
    NativeCompanionRosterProjection? Projection = null,
    IReadOnlyList<NativeCombatExecutionRevision>? ReadRevisions = null, string? Reason = null);

public static class NativeCompanionRecipientBinding
{
    /// <summary>Read the actual current roster and available invocations,
    /// including an unbound character. The existing relationship and individual
    /// owners load the complete state; the common binder performs the projection.
    /// No grant, lifecycle, health or resource mutation is authorized by this read.</summary>
    public static NativeCompanionOwnerRosterProjection ProjectOwnerLoaded(NativeCatalogSnapshot catalog,
        NativeCompanionRosterScope scope, INativeCompanionRosterReadAuthority authority)
    {
        NativeCompanionOwnerRosterProjection Fail(string status, string reason) => new(status, Reason: reason);
        if (scope is null || authority is null || scope.OwnerId == Guid.Empty || scope.CharacterId == Guid.Empty ||
            scope.RulesetId != catalog.RulesetId || scope.Fingerprint != catalog.Fingerprint ||
            scope.CharacterRevision < 0 || scope.RelationshipRevision < 0)
            return Fail("invalid-input", "Exact current owner, catalog and root revisions required.");
        if (authority.Load(scope) is not { } evidence || evidence.Scope != scope ||
            evidence.Relationships is not { } relationships ||
            relationships.CharacterId != scope.CharacterId.ToString("D") ||
            evidence.RestoredFeats is { } feats && feats.Scope.OwnerId != scope.OwnerId)
            return Fail("unauthorized", "Actual owner-loaded roster and acquisition evidence required.");
        if (relationships.Revision != scope.RelationshipRevision)
            return Fail("stale-revision", "Current relationship revision changed.");
        if (NativeRecipientFeatAcquisition.Combine(catalog, scope.CharacterId, scope.CharacterRevision,
                evidence.ClassAcquisitions, evidence.RestoredFeats) is not { } acquisitions ||
            evidence.CapacityGrants is null || evidence.Individuals is null ||
            evidence.Individuals.Any(e => e is null || e.Projection is null || e.Health is null ||
                e.Resources is null || e.StateRevision < 0 || e.Health.OwnerId != e.Projection.OccurrenceId))
            return Fail("invalid-acquisition-scope", "Complete independently restored acquisition and individual evidence required.");
        if (!NativeCreatureAdvancementBinding.ValidateIndividuals(scope.OwnerId,
                evidence.Individuals.Select(i => (i.Projection, i.StateRevision, i.Advancement))))
            return Fail("unresolved-advancement-evidence", "Exact current individual advancement evidence required.");
        var result = ProjectRoster(catalog, scope.CharacterId, scope.CharacterRevision, relationships,
            evidence.Individuals.Select(e => e.Projection).ToArray(), acquisitions, evidence.CapacityGrants,
            evidence.Selections, evidence.Individuals.Select(i => i.Advancement).OfType<NativeCreatureAdvancementEvidence>().ToArray());
        if (result.Status is not ("partial" or "unbound"))
            return Fail(result.Status, "Current roster must be reconciled before owner-backed projection.");
        // Do not display an entitlement preview as actual saved state if
        // the health/resource owner has not yet received a changed maximum.
        if (evidence.Individuals.Any(e => !NativeCompanionLifecycleReceiving.HasState(e,
                result.Creatures?.GetValueOrDefault(e.Projection.OccurrenceId))))
            return Fail("unresolved-individual-state", "Actual current health and resource entitlements must agree.");
        var revisions = new List<NativeCombatExecutionRevision> {
            new("character", relationships.CharacterId, scope.CharacterRevision, scope.CharacterRevision),
            new("companion-relationship", relationships.CharacterId, scope.RelationshipRevision, scope.RelationshipRevision)
        };
        foreach (var individual in evidence.Individuals)
        {
            var id = individual.Projection.OccurrenceId;
            revisions.Add(new("creature-state", id, individual.StateRevision, individual.StateRevision));
            revisions.Add(new("health", id, individual.Health.Revision, individual.Health.Revision));
        }
        if (!NativeCreatureSynchronization.AddReads(catalog,
                evidence.Individuals.Select(i => i.Advancement).OfType<NativeCreatureAdvancementEvidence>(), revisions))
            return Fail("unresolved-advancement-evidence", "Consistent external progression read dependencies required.");
        return new(result.Status, scope, relationships, result, revisions.AsReadOnly());
    }

    // Re-read actual catalog definitions from exact owner-restored scopes.
    // Class receipts and independently verified feat receipts are peers.
    // Neither catalog previews nor raw client-selected effects are evidence.
    internal static IReadOnlyList<NativeRecipientFeatureAcquisition>? ReadAcquisitions(
        NativeCatalogSnapshot catalog, Guid characterId, long characterRevision,
        IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> verified)
    {
        if (characterId == Guid.Empty || characterRevision < 0 ||
            verified.Any(v => v is null || v.CharacterId != characterId || v.CharacterRevision != characterRevision ||
                v.RulesetId != catalog.RulesetId || v.Fingerprint != catalog.Fingerprint ||
                v.Acquisitions is null || (v.NonClass is null
                    ? v.ClassLevel is < 1 or > 1000 || string.IsNullOrWhiteSpace(v.ClassId) ||
                      string.IsNullOrWhiteSpace(v.ClassOccurrenceId)
                    : v.ClassId is not null || v.ClassOccurrenceId is not null || v.ClassLevel != 0 ||
                      v.NonClass.Kind != "feat" || v.NonClass.AcceptedRevision < 0 ||
                      v.NonClass.AcceptedRevision > characterRevision || v.Acquisitions.Count != 1)) ||
            verified.Where(v => v.NonClass is null).Select(v => v.ClassOccurrenceId)
                .Distinct(StringComparer.Ordinal).Count() != verified.Count(v => v.NonClass is null) ||
            verified.Where(v => v.NonClass is not null).Select(v => v.NonClass!.OccurrenceId)
                .Distinct(StringComparer.Ordinal).Count() != verified.Count(v => v.NonClass is not null))
            return null;
        var acquired = new List<NativeRecipientFeatureAcquisition>();
        var seen = new HashSet<NativeFeatureAcquisitionIdentity>();
        var feats = new Dictionary<string, NativeNonClassAcquisitionIdentity>(StringComparer.Ordinal);
        foreach (var v in verified)
            foreach (var a in v.Acquisitions)
            {
                if (a is null || a.Identity is null) return null;
                var identity = a.Identity;
                if (v.NonClass is null
                    ? identity.NonClass is not null || identity.SourceId != v.ClassId ||
                      identity.ClassOccurrenceId != v.ClassOccurrenceId || identity.AcquisitionLevel > v.ClassLevel ||
                      identity.DecisionAcquisitionLevel > v.ClassLevel
                    : identity.NonClass != v.NonClass)
                    return null;
                if (!seen.Add(identity) || NativeRecipientFeatureGrants.Read(catalog, identity) is not { } canonical)
                    return null;
                if (v.NonClass is not null && !feats.TryAdd(identity.FeatureId, v.NonClass))
                    return null; // This bounded reader does not implement repeatable feats.
                acquired.Add(canonical);
            }
        // Only prerequisites with independently restored earlier feat receipts
        // are accepted. No class level, choice or free feat opportunity is invented.
        foreach (var feat in feats)
        {
            if (!catalog.TryGetById(feat.Key, out var definition) || definition is null ||
                NativeRecipientFeatureGrants.RequiredFeats(definition.Definition) is not { } required ||
                required.Any(id => !feats.TryGetValue(id, out var prior) ||
                    prior.AcceptedRevision >= feat.Value.AcceptedRevision))
                return null;
        }
        return acquired;
    }

    internal static IReadOnlyList<NativeCompanionEntitlement> Entitlements(Guid owner,
        IReadOnlyList<NativeRecipientFeatureAcquisition> canonical) =>
        canonical.Where(a => a.CompanionInvocation is not null)
            .Select(a => a.CompanionInvocation!.Bind(owner.ToString("D"), a.Identity)).ToArray();

    internal static NativeCompanionCreatureFacts Facts(NativeEffectiveCreatureProjection projection)
    {
        // Typed capability facts retain category-specific completeness.
        // Legacy untyped capability and template sets remain unknown, and
        // absence is never inferred from imported prose or incomplete coverage.
        var hd = projection.Values.GetValueOrDefault("hit-dice.maximum");
        return projection.Status == "partial"
            ? new(projection.DefinitionId, Type: projection.CreatureTypeId, Size: projection.SizeId,
                ChallengeRating: projection.ChallengeRating,
                HitDice: hd is { Status: "resolved", Value: int count } ? count : null,
                TypedCapabilities: projection.CapabilityFacts)
            : new(projection.DefinitionId);
    }

    private static bool IndependentCharacter(NativeRecipientGrantOccurrence grant) =>
        grant.Recipient == "character" && grant.EligibilityKey is null && grant.Executor != "companion" &&
        grant.ResourceProvider is not ("companion" or "relationship");

    internal static NativeRecipientGrantResolution ResolveIndependentCharacter(string ownerId,
        IReadOnlyList<NativeRecipientFeatureAcquisition> acquired) =>
        NativeRecipientFeatureGrants.Resolve(acquired, acquired.SelectMany(a => a.Grants)
            .Where(IndependentCharacter)
            .Select(g => new NativeRecipientGrantBinding(g.Identity, ownerId, "eligible", true,
                g.Executor == "character" ? ownerId : null,
                g.ResourceProvider == "character" ? ownerId : null)).ToArray());

    // Compose only already verified, applicable personal training through the
    // ordinary character projector. This is not a second progression path.
    internal static NativeCharacterRequest ApplyCharacterTraining(NativeCharacterRequest primary,
        string ownerId, NativeRecipientGrantResolution resolved)
    {
        var contributions = resolved.Contributions.Where(g => g.Recipient == "character" &&
            g.RecipientOccurrenceId == ownerId).ToArray();
        if (contributions.Length == 0) return primary;
        return primary with
        {
            EarnedSkillModifiers = (primary.EarnedSkillModifiers ?? [])
                .Concat(contributions.Select(g => g.SkillModifier()).OfType<NativeCharacterSkillModifierGrant>()).ToArray(),
            EarnedSkillProficiencies = (primary.EarnedSkillProficiencies ?? [])
                .Concat(contributions.Select(g => g.SkillProficiency()).OfType<NativeCharacterSkillProficiencyGrant>()).ToArray(),
            EarnedCompetencyTraining = (primary.EarnedCompetencyTraining ?? [])
                .Concat(contributions.Select(g => g.CompetencyTraining()).OfType<NativeCompetencyTrainingGrant>()).ToArray()
        };
    }

    internal static NativeCompanionBoundProjection Project(NativeCatalogSnapshot catalog,
        Guid owner, long characterRevision, NativeCompanionRelationshipState state,
        NativeEffectiveCreatureRequest request,
        IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> verified,
        IReadOnlyList<NativeCompanionCapacityGrant> verifiedCapacity)
    {
        // Preserve the existing single-recipient contract. A multi-slot owner
        // must supply the complete roster and explicit per-grant selection.
        if (state.Maintained.Count > 1)
        {
            var ownerId = owner.ToString("D");
            if (state.CharacterId != ownerId || state.Revision < 0 ||
                ReadAcquisitions(catalog, owner, characterRevision, verified) is not { } acquired)
                return new("invalid-acquisition-scope");
            var entitlements = Entitlements(owner, acquired);
            if (NativeCompanionRelationships.CheckCapacity(ownerId, state.Maintained, [],
                    NativeCompanionRelationships.ResolveCapacity(ownerId, verifiedCapacity)) != "resolved")
                return new("unresolved-capacity", Entitlements: entitlements);
            return new("recipient-selection-required", Grants: ResolveIndependentCharacter(ownerId, acquired),
                Entitlements: entitlements);
        }
        var roster = ProjectRoster(catalog, owner, characterRevision, state,
            state.Maintained.Count == 0 ? [] : [request], verified, verifiedCapacity);
        return new(roster.Status, roster.Creatures?.GetValueOrDefault(request.OccurrenceId),
            roster.Grants, roster.Entitlements);
    }

    internal static NativeCompanionRosterProjection ProjectRoster(NativeCatalogSnapshot catalog,
        Guid owner, long characterRevision, NativeCompanionRelationshipState state,
        IReadOnlyList<NativeEffectiveCreatureRequest> requests,
        IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> verified,
        IReadOnlyList<NativeCompanionCapacityGrant> verifiedCapacity,
        IReadOnlyList<NativeCompanionRecipientSelection>? selections = null,
        IReadOnlyList<NativeCreatureAdvancementEvidence>? advancements = null)
    {
        var ownerId = owner.ToString("D");
        if (state.CharacterId != ownerId || state.Revision < 0 ||
            ReadAcquisitions(catalog, owner, characterRevision, verified) is not { } acquired)
            return new("invalid-acquisition-scope");
        var entitlements = Entitlements(owner, acquired);
        var capacity = NativeCompanionRelationships.ResolveCapacity(ownerId, verifiedCapacity);
        if (NativeCompanionRelationships.CheckCapacity(ownerId, state.Maintained, [], capacity) != "resolved")
            return new("unresolved-capacity", Entitlements: entitlements);
        // Unknown attached references are not merely ineligible earned
        // sources. The old roster must first receive its authorized loss
        // transition before projection or further execution.
        if (state.Maintained.Any(rel => rel.InvocationOccurrenceIds.Any(id =>
                !entitlements.Any(e => e.OccurrenceId == id))))
            return new("invalid-acquisition-scope", Entitlements: entitlements);
        var all = acquired.SelectMany(a => a.Grants).ToArray();
        var byRelationship = state.Maintained.ToDictionary(r => r.RelationshipId, StringComparer.Ordinal);
        selections ??= [];
        if (selections.Count > all.Length || selections.Any(s => s is null ||
                !byRelationship.ContainsKey(s.RelationshipId) ||
                !all.Any(g => g.Identity == s.Grant && !IndependentCharacter(g))) ||
            selections.Select(s => s.Grant).Distinct().Count() != selections.Count)
            return new("invalid-recipient-selection", Entitlements: entitlements);
        if (state.Maintained.Count == 0)
            return requests.Count == 0
                ? new("unbound", Grants: ResolveIndependentCharacter(ownerId, acquired), Entitlements: entitlements)
                : new("invalid-recipient", Entitlements: entitlements);
        if (requests.Count != state.Maintained.Count ||
            requests.Select(r => r.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != requests.Count ||
            state.Maintained.Any(r => r.InvocationOccurrenceIds.Distinct(StringComparer.Ordinal).Count() != r.InvocationOccurrenceIds.Count ||
                !requests.Any(q => q.OccurrenceId == r.CreatureOccurrenceId && q.DefinitionId == r.DefinitionId)))
            return new("invalid-recipient", Entitlements: entitlements);

        if (!NativeCreatureAdvancementBinding.ValidateRoster(catalog, owner, characterRevision,
                verified, requests, advancements))
            return new("unresolved-advancement-evidence", Entitlements: entitlements);
        var advancementByIndividual = (advancements ?? []).ToDictionary(a => a.Scope.OccurrenceId, StringComparer.Ordinal);
        NativeEffectiveCreatureProjection? Resolve(NativeEffectiveCreatureRequest q,
            IReadOnlyList<NativeCreatureStatisticInputs>? layers = null,
            IReadOnlyList<NativeApplicableRecipientGrant>? traits = null) =>
            advancementByIndividual.TryGetValue(q.OccurrenceId, out var advancement)
                ? NativeCreatureAdvancement.ProjectEvidence(catalog, advancement.Scope, advancement,
                    q, layers, traits).Creature
                : NativeEffectiveCreature.Resolve(catalog, q, layers, recipientTraits: traits);
        var resolvedBases = requests.Select(q => (q.OccurrenceId, Projection: Resolve(q))).ToArray();
        if (resolvedBases.Any(p => p.Projection is null))
            return new("unresolved-advancement-evidence", Entitlements: entitlements);
        var bases = resolvedBases.ToDictionary(p => p.OccurrenceId, p => p.Projection!, StringComparer.Ordinal);
        if (bases.Values.Any(b => b.Status != "partial"))
            return new("unresolved-creature", bases, Entitlements: entitlements);
        var facts = bases.ToDictionary(p => p.Key, p => Facts(p.Value), StringComparer.Ordinal);
        var attached = state.Maintained.ToDictionary(r => r.RelationshipId,
            r => entitlements.Where(e => r.InvocationOccurrenceIds.Contains(e.OccurrenceId, StringComparer.Ordinal)).ToArray(),
            StringComparer.Ordinal);
        if (state.Maintained.Any(r => !NativeCompanionRelationships.HasAccess(ownerId,
                facts[r.CreatureOccurrenceId], attached[r.RelationshipId])))
            return new("unresolved-access", bases, Entitlements: entitlements);
        var selected = selections.ToDictionary(s => s.Grant, s => s.RelationshipId);
        var bindings = new List<NativeRecipientGrantBinding>();
        bool missingSelection = false;
        foreach (var grant in all)
        {
            if (IndependentCharacter(grant))
            {
                bindings.Add(new(grant.Identity, ownerId, "eligible", true,
                    grant.Executor == "character" ? ownerId : null,
                    grant.ResourceProvider == "character" ? ownerId : null));
                continue;
            }
            var relationship = selected.TryGetValue(grant.Identity, out var selectedRelationship)
                ? byRelationship[selectedRelationship]
                : state.Maintained.Count == 1 ? state.Maintained[0] : null;
            if (relationship is null) { missingSelection = true; continue; }
            string? Role(string? role) => role switch
            {
                "character" => ownerId,
                "companion" => relationship.CreatureOccurrenceId,
                "relationship" => relationship.RelationshipId,
                _ => null
            };
            var source = grant.Identity.Acquisition;
            var matching = attached[relationship.RelationshipId].Where(e => e.AcquisitionIdentity is { } a &&
                a.SourceId == source.SourceId && a.ClassOccurrenceId == source.ClassOccurrenceId &&
                a.NonClass == source.NonClass &&
                e.AdvancementGrantSelectorIds?.Contains(grant.EligibilityKey ?? "", StringComparer.Ordinal) == true)
                .Select(e => NativeCompanionRelationships.Evaluate(e.Eligibility, facts[relationship.CreatureOccurrenceId])).ToArray();
            var eligibility = matching.Contains(NativeCompanionEligibilityStatus.Eligible) ? "eligible" :
                matching.Length == 0 || matching.Contains(NativeCompanionEligibilityStatus.Unresolved)
                    ? "unresolved" : "ineligible";
            if (Role(grant.Recipient) is string recipient)
                bindings.Add(new(grant.Identity, recipient, eligibility, true,
                    Role(grant.Executor), Role(grant.ResourceProvider)));
        }
        var resolved = NativeRecipientFeatureGrants.Resolve(acquired, bindings);
        var projected = new Dictionary<string, NativeEffectiveCreatureProjection>(StringComparer.Ordinal);
        bool eligibilityConflict = false;
        foreach (var request in requests)
        {
            var contributions = resolved.Contributions.Where(g => g.Recipient == "companion" &&
                g.RecipientOccurrenceId == request.OccurrenceId).ToArray();
            var applicable = request.Applicable ?? new();
            var effective = Resolve(request with
            {
                ApplicableRecipientOccurrenceId = request.OccurrenceId,
                Applicable = applicable with { SourceOccurrenceKeys = (applicable.SourceOccurrenceKeys ?? [])
                    .Concat(contributions.Where(g => g.EffectKind is "skill-modifier" or "skill-proficiency" or "competency-ranks")
                        .Select(g => g.OccurrenceKey))
                    .Distinct(StringComparer.Ordinal).ToArray() },
                // An already owner-materialized, exactly equivalent training
                // occurrence is not awarded twice by a live entitlement. Keep
                // existing duplicates/conflicting payloads for ordinary validation.
                SkillModifierGrants = (request.SkillModifierGrants ?? [])
                    .Concat(contributions.Select(g => g.SkillModifier()).OfType<NativeCharacterSkillModifierGrant>()
                        .Where(g => !(request.SkillModifierGrants ?? []).Contains(g))).ToArray(),
                SkillProficiencyGrants = (request.SkillProficiencyGrants ?? [])
                    .Concat(contributions.Select(g => g.SkillProficiency()).OfType<NativeCharacterSkillProficiencyGrant>()
                        .Where(g => !(request.SkillProficiencyGrants ?? []).Contains(g))).ToArray(),
                CompetencyGrants = (request.CompetencyGrants ?? [])
                    .Concat(contributions.Select(g => g.CompetencyTraining()).OfType<NativeCompetencyTrainingGrant>()
                        .Where(g => !(request.CompetencyGrants ?? []).Contains(g))).ToArray()
            }, contributions.Select(g => g.Statistics()).OfType<NativeCreatureStatisticInputs>().ToArray(),
                contributions.Where(g => g.EffectKind == "trait").ToArray());
            if (effective is null)
                return new("unresolved-advancement-evidence", Entitlements: entitlements);
            // If a grant changes a characteristic used by an attached
            // eligibility predicate, do not silently select pre- or post-grant
            // precedence. Withhold this individual's effective grant projection
            // when eligibility would change; an explicit source rule is needed.
            var relationship = state.Maintained.Single(r => r.CreatureOccurrenceId == request.OccurrenceId);
            if (effective.Status == "partial" && attached[relationship.RelationshipId].Any(e =>
                NativeCompanionRelationships.Evaluate(e.Eligibility, facts[request.OccurrenceId]) !=
                NativeCompanionRelationships.Evaluate(e.Eligibility, Facts(effective))))
            {
                eligibilityConflict = true;
                continue;
            }
            var spellAccess = (effective.RecipientSpellAccess ?? [])
                .Concat(resolved.SpellAccess(catalog, "companion", request.OccurrenceId) ?? []).ToArray();
            if (spellAccess.GroupBy(s => (s.Scope.GrantId, s.Scope.SourceId, s.Access.SpellId))
                .Any(group => group.Count() != 1))
                return new("unresolved-spell-access", Entitlements: entitlements);
            projected.Add(request.OccurrenceId, effective.Status == "partial"
                ? effective with { RecipientSpellAccess = spellAccess.Length == 0 ? null : Array.AsReadOnly(spellAccess) }
                : effective);
        }
        return new(eligibilityConflict ? "unresolved-eligibility-composition" :
            projected.Values.Any(p => p.Status != "partial") ? "unresolved-creature" :
            missingSelection ? "recipient-selection-required" : "partial", projected,
            eligibilityConflict ? null : resolved, entitlements);
    }
}
