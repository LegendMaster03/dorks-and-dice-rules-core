using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Existing owner loads actual current roster and, on replacement,
/// the actual departing individual. The fresh occurrence is represented
/// solely by an establishment selector, never by a fake saved snapshot.
/// On acquire/bond, Scope.Individual and Lifecycle.Individual identify the
/// proposed fresh occurrence at its initial zero revision, not a read of
/// previously existing state. On replacement both identify the actual old
/// individual and Lifecycle.Replacement identifies the staged fresh one.</summary>
public sealed record NativeCompanionEstablishmentLifecycleEvidence(NativeCompanionOwnerScope Scope,
    NativeCompanionRelationshipState Relationships,
    IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> Acquisitions,
    IReadOnlyList<NativeCompanionCapacityGrant> CapacityGrants,
    NativeCompanionLifecycleReceivingRequest Lifecycle,
    NativeCreatureEstablishmentScope Creation,
    NativeCompanionIndividualEvidence? Departing = null,
    IReadOnlyList<NativeCompanionIndividualEvidence>? OtherIndividuals = null);

/// <summary>Composition of the same existing owners, not another
/// persistence service. LoadCompound restores actual current dependencies.
/// Establishment Load restores the exact proposed authorized creation.
/// AuthorizesLifecycle and CanReceiveAtomically receive the staged incoming
/// state and verify the entire operation. The final gate must receive unused
/// identity, all costs, final individual, both receipts and roster atomically.
/// No predicate writes state.</summary>
public interface INativeCompanionEstablishmentLifecycleAuthority : INativeCompanionOwnerReceivingAuthority,
    INativeCreatureEstablishmentAuthority
{
    NativeCompanionEstablishmentLifecycleEvidence? LoadCompound(NativeCompanionOwnerScope scope);
}

internal static class NativeCompanionEstablishmentLifecycle
{
    internal static NativeCompanionLifecycleReceivingPlan Plan(NativeCatalogSnapshot catalog,
        NativeCompanionOwnerScope scope, INativeCompanionEstablishmentLifecycleAuthority authority)
    {
        NativeCompanionLifecycleReceivingPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (authority.LoadCompound(scope) is not { } e || e.Scope != scope ||
            e.Relationships is not { } roster || roster.CharacterId != scope.CharacterId.ToString("D") ||
            roster.Revision != scope.RelationshipRevision || roster.Maintained is null ||
            e.Acquisitions is null || e.CapacityGrants is null ||
            e.Lifecycle is not { Command: { Procedure: { } procedure } command } r ||
            r.RulesetId != scope.RulesetId || r.Fingerprint != scope.Fingerprint ||
            r.ExpectedCharacterRevision != scope.CharacterRevision || command.ExpectedRevision != scope.RelationshipRevision ||
            command.CharacterId != roster.CharacterId || command.EventId != scope.EventId || r.Individual != scope.Individual ||
            procedure.Operation is not (NativeCompanionLifecycleOperation.Acquire or NativeCompanionLifecycleOperation.Bond or
                NativeCompanionLifecycleOperation.Replace) ||
            e.Creation is not { Individual: { } fresh, Operation: NativeCreatureEstablishmentOperation.Create } ||
            fresh.OwnerId != scope.OwnerId || fresh.RulesetId != scope.RulesetId || fresh.Fingerprint != scope.Fingerprint ||
            fresh.StateRevision != 0 || e.Creation.EventId == scope.EventId ||
            command.ProposedRelationship is not { } proposed ||
            proposed.CreatureOccurrenceId != fresh.OccurrenceId || proposed.DefinitionId != fresh.DefinitionId ||
            roster.Maintained.Any(rel => rel is null || rel.CreatureOccurrenceId == fresh.OccurrenceId))
            return Fail("invalid-input", "Exact fresh establishment, actual roster and lifecycle operation required.");
        bool replace = procedure.Operation == NativeCompanionLifecycleOperation.Replace;
        var freshRevision = new NativeCompanionIndividualRevision(fresh.OccurrenceId, 0, 0);
        if (replace ? e.Departing is not { } old || old.Projection is null || old.Health is null ||
            old.Projection.OccurrenceId != scope.Individual.OccurrenceId ||
            old.StateRevision != scope.Individual.StateRevision || old.Health.Revision != scope.Individual.HealthRevision ||
            r.Replacement != freshRevision : e.Departing is not null || r.Replacement is not null || scope.Individual != freshRevision)
            return Fail("stale-revision", "Exact actual departing individual or proposed fresh identity required.");
        var others = e.OtherIndividuals ?? [];
        if (others.Any(i => i is null || i.Projection is null || i.Health is null || i.Resources is null ||
            i.Projection.OccurrenceId == fresh.OccurrenceId) || e.Departing is { } departing && departing.Resources is null ||
            !NativeCreatureAdvancementBinding.ValidateIndividuals(scope.OwnerId,
                others.Concat(e.Departing is { } actual ? [actual] : Array.Empty<NativeCompanionIndividualEvidence>())
                    .Select(i => (i.Projection, i.StateRevision, i.Advancement))))
            return Fail("unresolved-advancement-evidence", "Complete actual maintained individual snapshots required.");
        var creation = NativeCreatureEstablishmentReceiving.StageCreation(catalog, e.Creation, authority);
        if (creation.Status != "ready-for-owner-commit" || !creation.RequiresUnusedOccurrence ||
            creation.Individual is not { } advancement || creation.Health is not { } health ||
            creation.Resources is not { } resources)
            return Fail(creation.Status, creation.Reason ?? "Governed establishment did not resolve.");
        var incoming = new NativeCompanionIndividualEvidence(advancement.Projection, 0, health, resources, advancement);
        var state = new NativeCompanionLifecycleReceivingState(scope.CharacterId, scope.CharacterRevision,
            roster, e.Acquisitions, e.CapacityGrants, replace ? e.Departing! : incoming,
            replace ? incoming : null, others);
        return NativeCompanionLifecycleReceiving.Plan(catalog, state, r, authority, creation);
    }
}
