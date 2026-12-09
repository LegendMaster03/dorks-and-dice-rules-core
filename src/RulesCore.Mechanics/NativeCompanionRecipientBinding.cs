using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Internal, read-only composition over owner-loaded evidence. It does
/// not receive public grant requests, authorize activity, or persist state.</summary>
internal sealed record NativeCompanionBoundProjection(string Status,
    NativeEffectiveCreatureProjection? Creature = null,
    NativeRecipientGrantResolution? Grants = null,
    IReadOnlyList<NativeCompanionEntitlement>? Entitlements = null);

internal static class NativeCompanionRecipientBinding
{
    // Re-read the actual catalog from the exact restored class occurrences.
    // The existing class-decision receiver validates the saved acquisition
    // receipts; this kernel must not be called with a catalog preview.
    internal static IReadOnlyList<NativeRecipientFeatureAcquisition>? ReadAcquisitions(
        NativeCatalogSnapshot catalog, Guid characterId, long characterRevision,
        IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> verified)
    {
        if (characterId == Guid.Empty || characterRevision < 0 ||
            verified.Any(v => v.CharacterId != characterId || v.CharacterRevision != characterRevision ||
                v.RulesetId != catalog.RulesetId || v.Fingerprint != catalog.Fingerprint ||
                v.ClassLevel is < 1 or > 1000 || string.IsNullOrWhiteSpace(v.ClassId) ||
                string.IsNullOrWhiteSpace(v.ClassOccurrenceId)) ||
            verified.Select(v => v.ClassOccurrenceId).Distinct(StringComparer.Ordinal).Count() != verified.Count)
            return null;
        var acquired = new List<NativeRecipientFeatureAcquisition>();
        var seen = new HashSet<NativeFeatureAcquisitionIdentity>();
        foreach (var v in verified)
            foreach (var a in v.Acquisitions)
            {
                var identity = a.Identity;
                if (identity.SourceId != v.ClassId || identity.ClassOccurrenceId != v.ClassOccurrenceId ||
                    identity.AcquisitionLevel > v.ClassLevel || identity.DecisionAcquisitionLevel > v.ClassLevel ||
                    !seen.Add(identity) || NativeRecipientFeatureGrants.Read(catalog, identity) is not { } canonical)
                    return null;
                acquired.Add(canonical);
            }
        return acquired;
    }

    internal static IReadOnlyList<NativeCompanionEntitlement> Entitlements(Guid owner,
        IReadOnlyList<NativeRecipientFeatureAcquisition> canonical) =>
        canonical.Where(a => a.CompanionInvocation is not null)
            .Select(a => a.CompanionInvocation!.Bind(owner.ToString("D"), a.Identity)).ToArray();

    internal static NativeCompanionCreatureFacts Facts(NativeEffectiveCreatureProjection projection)
    {
        // Type, CR, capabilities and templates are not yet normalized by A.
        // Do not derive them from imported prose or treat an unknown set as empty.
        var hd = projection.Values.GetValueOrDefault("hit-dice.maximum");
        return projection.Status == "partial"
            ? new(projection.DefinitionId, Size: projection.SizeId,
                HitDice: hd is { Status: "resolved", Value: int count } ? count : null)
            : new(projection.DefinitionId);
    }

    internal static NativeCompanionBoundProjection Project(NativeCatalogSnapshot catalog,
        Guid owner, long characterRevision, NativeCompanionRelationshipState state,
        NativeEffectiveCreatureRequest request,
        IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> verified,
        IReadOnlyList<NativeCompanionCapacityGrant> verifiedCapacity)
    {
        var ownerId = owner.ToString("D");
        if (state.CharacterId != ownerId || state.Revision < 0 ||
            ReadAcquisitions(catalog, owner, characterRevision, verified) is not { } acquired)
            return new("invalid-acquisition-scope");
        var entitlements = Entitlements(owner, acquired);
        var capacity = NativeCompanionRelationships.ResolveCapacity(ownerId, verifiedCapacity);
        if (NativeCompanionRelationships.CheckCapacity(ownerId, state.Maintained, [], capacity) != "resolved")
            return new("unresolved-capacity", Entitlements: entitlements);
        // Multiple slots require an explicit, owner-verified per-grant selection.
        // Do not implicitly broadcast advancement to every maintained individual.
        if (state.Maintained.Count != 1)
            return new(state.Maintained.Count == 0 ? "unbound" : "recipient-selection-required",
                Grants: NativeRecipientFeatureGrants.Resolve(acquired, acquired.SelectMany(a => a.Grants)
                    .Where(g => g.Recipient == "character" && g.EligibilityKey is null && g.Executor != "companion" &&
                        g.ResourceProvider is not ("companion" or "relationship"))
                    .Select(g => new NativeRecipientGrantBinding(g.Identity, ownerId, "eligible", true,
                        g.Executor == "character" ? ownerId : null,
                        g.ResourceProvider == "character" ? ownerId : null)).ToArray()),
                Entitlements: entitlements);
        var relationship = state.Maintained[0];
        if (relationship.DefinitionId != request.DefinitionId ||
            relationship.CreatureOccurrenceId != request.OccurrenceId ||
            relationship.InvocationOccurrenceIds.Distinct(StringComparer.Ordinal).Count() != relationship.InvocationOccurrenceIds.Count)
            return new("invalid-recipient", Entitlements: entitlements);
        var projector = new NativeCreatureProjector(catalog);
        var basis = projector.ProjectEffective(request);
        if (basis.Status != "partial") return new("unresolved-creature", basis, Entitlements: entitlements);
        var facts = Facts(basis);
        var attached = entitlements.Where(e => relationship.InvocationOccurrenceIds.Contains(e.OccurrenceId,
            StringComparer.Ordinal)).ToArray();
        if (!NativeCompanionRelationships.HasAccess(ownerId, facts, attached))
            return new("unresolved-access", basis, Entitlements: entitlements);
        string? Role(string? role) => role switch
        {
            "character" => ownerId,
            "companion" => relationship.CreatureOccurrenceId,
            "relationship" => relationship.RelationshipId,
            _ => null
        };
        var bindings = new List<NativeRecipientGrantBinding>();
        foreach (var grant in acquired.SelectMany(a => a.Grants))
        {
            string eligibility;
            if (grant.Recipient == "character" && grant.EligibilityKey is null &&
                grant.Executor != "companion" && grant.ResourceProvider is not ("companion" or "relationship"))
                eligibility = "eligible";
            else
            {
                var source = grant.Identity.Acquisition;
                var matching = attached.Where(e => e.AcquisitionIdentity is { } a &&
                    a.SourceId == source.SourceId && a.ClassOccurrenceId == source.ClassOccurrenceId &&
                    e.AdvancementGrantSelectorIds?.Contains(grant.EligibilityKey ?? "", StringComparer.Ordinal) == true)
                    .Select(e => NativeCompanionRelationships.Evaluate(e.Eligibility, facts)).ToArray();
                eligibility = matching.Contains(NativeCompanionEligibilityStatus.Eligible) ? "eligible" :
                    matching.Length == 0 || matching.Contains(NativeCompanionEligibilityStatus.Unresolved)
                        ? "unresolved" : "ineligible";
            }
            if (Role(grant.Recipient) is string recipient)
                bindings.Add(new(grant.Identity, recipient, eligibility, true,
                    Role(grant.Executor), Role(grant.ResourceProvider)));
        }
        var resolved = NativeRecipientFeatureGrants.Resolve(acquired, bindings);
        var contributions = resolved.Contributions.Where(g => g.Recipient == "companion" &&
            g.RecipientOccurrenceId == relationship.CreatureOccurrenceId).ToArray();
        // A consumes the existing B training adapters. Capability references are
        // retained in the grant resolution but are not executable permissions.
        var applicable = request.Applicable ?? new();
        var projected = projector.ProjectEffective(request with
        {
            ApplicableRecipientOccurrenceId = request.OccurrenceId,
            Applicable = applicable with { SourceOccurrenceKeys = (applicable.SourceOccurrenceKeys ?? [])
                .Concat(contributions.Where(g => g.EffectKind != "capability").Select(g => g.OccurrenceKey))
                .Distinct(StringComparer.Ordinal).ToArray() },
            SkillModifierGrants = (request.SkillModifierGrants ?? [])
                .Concat(contributions.Select(g => g.SkillModifier()).OfType<NativeCharacterSkillModifierGrant>()).ToArray(),
            SkillProficiencyGrants = (request.SkillProficiencyGrants ?? [])
                .Concat(contributions.Select(g => g.SkillProficiency()).OfType<NativeCharacterSkillProficiencyGrant>()).ToArray(),
            CompetencyGrants = (request.CompetencyGrants ?? [])
                .Concat(contributions.Select(g => g.CompetencyTraining()).OfType<NativeCompetencyTrainingGrant>()).ToArray()
        });
        return new(projected.Status == "partial" ? "partial" : "unresolved-creature", projected, resolved, entitlements);
    }
}
