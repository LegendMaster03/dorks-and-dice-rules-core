using RulesCore.Content;

namespace RulesCore.Mechanics;

// Read dependencies supplied by the actual individual, health, condition,
// equipment and resource owners. No state is stored by the Companion System.
internal sealed record NativeCompanionIndividualEvidence(NativeEffectiveCreatureRequest Projection,
    long StateRevision, NativeHealthState Health, IReadOnlyList<NativeResource> Resources);

internal sealed record NativeCompanionIndividualRevision(string OccurrenceId, long StateRevision, long HealthRevision);

internal sealed record NativeCompanionLifecycleReceivingState(Guid CharacterId, long CharacterRevision,
    NativeCompanionRelationshipState Relationships,
    IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> Acquisitions,
    IReadOnlyList<NativeCompanionCapacityGrant> CapacityGrants,
    NativeCompanionIndividualEvidence Individual, NativeCompanionIndividualEvidence? Replacement = null);

internal sealed record NativeCompanionLifecycleReceivingRequest(string RulesetId, string Fingerprint,
    long ExpectedCharacterRevision, NativeCompanionIndividualRevision Individual,
    NativeCompanionLifecycleCommand Command, NativeCompanionIndividualRevision? Replacement = null,
    NativeHealthCommand? Recovery = null, NativeCompanionNewEntitlementBalances? NewBalances = null);

internal sealed record NativeCompanionNewEntitlementBalances(IReadOnlyDictionary<string, int> HitDice,
    IReadOnlyDictionary<string, int> Resources);

internal sealed record NativeCompanionLifecycleReceivingPlan(string Status,
    NativeCompanionRelationshipState? Relationships = null,
    NativeEffectiveCreatureProjection? EffectiveCreature = null,
    NativeRecipientGrantResolution? Grants = null,
    NativeHealthResult? Recovery = null,
    string? PreviousCreatureOccurrenceId = null,
    IReadOnlyList<string>? NewReceiptIds = null,
    IReadOnlyList<NativeCombatExecutionRevision>? Revisions = null, string? Reason = null,
    NativeHealthState? EntitlementHealth = null, IReadOnlyList<NativeResource>? EntitlementResources = null);

internal interface INativeCompanionLifecycleReceivingAuthority : INativeCompanionLifecycleAuthority, INativeHealthAuthority
{
    // Verify actual owner, complete current acquisitions/roster, individual
    // identities, independent saved HP/HD/resource/condition/equipment state,
    // actual source-specific lifecycle terms and costs, and fresh receipts.
    // Any supplied new pool/resource balance requires explicit source evidence;
    // new entitlements are not implicit healing or recovery.
    // Replacement must load an independent individual, not cloned old state.
    bool AuthorizesLifecycle(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionLifecycleReceivingRequest request);
    bool CanClaimReceipts(NativeCompanionLifecycleReceivingState state, IReadOnlyList<string> ids);
    // Existing owners receive the relationship, actual procedure effects and
    // source costs (including manifestation/position/encounter mapping where
    // required), the optional health candidate and all receipt claims together.
    // Refuse when any required owner cannot receive; this predicate writes nothing.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionLifecycleReceivingRequest request, NativeCompanionLifecycleReceivingPlan candidate);
}

/// <summary>Bounded single-recipient lifecycle receiving over canonical earned
/// acquisitions and actual individual snapshots. No replacement health reset,
/// arbitrary healing, revival, or source-specific manifestation policy.</summary>
internal static class NativeCompanionLifecycleReceiving
{
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;
    private static NativeCompanionLifecycleReceivingPlan Fail(string status, string reason) => new(status, Reason: reason);

    private static bool Matches(NativeCompanionIndividualEvidence e, NativeCompanionIndividualRevision revision) =>
        Id(e.Projection.OccurrenceId) && e.Projection.OccurrenceId == revision.OccurrenceId &&
        e.Health.OwnerId == revision.OccurrenceId && e.StateRevision >= 0 &&
        e.StateRevision == revision.StateRevision && e.Health.Revision == revision.HealthRevision;

    private static bool HasState(NativeCompanionIndividualEvidence e, NativeEffectiveCreatureProjection? p)
    {
        if (p is null || p.Status != "partial" || p.OccurrenceId != e.Projection.OccurrenceId ||
            p.DefinitionId != e.Projection.DefinitionId || !NativeHealthResolution.Valid(e.Health) ||
            p.Values.GetValueOrDefault("hit-points.maximum") is not { Status: "resolved", Value: int max } ||
            max != e.Health.MaximumHitPoints ||
            p.Values.GetValueOrDefault("hit-dice.maximum")?.Status != "resolved" ||
            !p.HitDice.ToHashSet().SetEquals(e.Health.HitDice.Select(d => d.Entitlement)) ||
            p.Issues.Any(i => i.Code == "resource-entitlements-unresolved") ||
            e.Resources.Any(r => r is null || r.Current is not int current || current < 0 || current > r.Maximum) ||
            e.Resources.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != e.Resources.Count)
            return false;
        return p.Resources.ToHashSet().SetEquals(e.Resources.Select(r => r with { Current = null }));
    }

    internal static NativeCompanionLifecycleReceivingPlan Plan(NativeCatalogSnapshot catalog,
        NativeCompanionLifecycleReceivingState state, NativeCompanionLifecycleReceivingRequest r,
        INativeCompanionLifecycleReceivingAuthority authority)
    {
        if (r.RulesetId != catalog.RulesetId || r.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (state.CharacterRevision != r.ExpectedCharacterRevision ||
            state.Relationships.Revision != r.Command.ExpectedRevision ||
            !Matches(state.Individual, r.Individual) ||
            (state.Replacement is null) != (r.Replacement is null) ||
            state.Replacement is { } replacement && !Matches(replacement, r.Replacement!))
            return Fail("stale-revision", "Current character, relationship or individual state changed.");
        var operation = r.Command.Procedure.Operation;
        var acquisition = operation is NativeCompanionLifecycleOperation.Acquire or NativeCompanionLifecycleOperation.Bond;
        var replacing = operation == NativeCompanionLifecycleOperation.Replace;
        var recovering = operation is NativeCompanionLifecycleOperation.Recover or NativeCompanionLifecycleOperation.Restore;
        if (state.CharacterId.ToString("D") != state.Relationships.CharacterId ||
            !Id(r.Command.EventId) || replacing != (state.Replacement is not null) ||
            recovering != (r.Recovery is not null) ||
            r.NewBalances is not null && (!acquisition && !replacing ||
                r.NewBalances.HitDice is null || r.NewBalances.Resources is null) ||
            r.Recovery is { } health && (!Id(health.EventId) || health.EventId == r.Command.EventId ||
                health.Operation is not (NativeHealthOperation.Heal or NativeHealthOperation.SpendHitDie or NativeHealthOperation.RecoverHitDice)) ||
            state.Replacement is { } independent && independent.Projection.OccurrenceId == state.Individual.Projection.OccurrenceId ||
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, state.CharacterId, state.CharacterRevision, state.Acquisitions)
                is not { } canonical)
            return Fail("invalid-input", "Exact owner scope and explicitly authorized lifecycle inputs required.");
        var entitlements = NativeCompanionRecipientBinding.Entitlements(state.CharacterId, canonical);
        // This receiving increment uses the existing single-maintained-recipient
        // binder. Multiple slots require explicit selection, not implicit broadcast.
        if (state.Relationships.Maintained.Count > 1)
            return Fail("recipient-selection-required", "A complete single-recipient roster is required.");
        var current = state.Relationships.Maintained.SingleOrDefault(rel => rel.RelationshipId == r.Command.RelationshipId);
        if (acquisition ? current is not null || r.Command.ProposedRelationship?.CreatureOccurrenceId != r.Individual.OccurrenceId :
            current?.CreatureOccurrenceId != r.Individual.OccurrenceId)
            return Fail("invalid-individual", "The snapshot does not identify the current or proposed individual.");
        if (!authority.AuthorizesLifecycle(catalog, state, r))
            return Fail("unauthorized", "Existing owner did not verify the exact lifecycle procedure.");

        var projector = new NativeCreatureProjector(catalog);
        var baseCreature = projector.ProjectEffective(state.Individual.Projection);
        if (baseCreature.Status != "partial")
            return Fail("unresolved-creature", "A native effective individual is required.");
        NativeEffectiveCreatureProjection? newBase = null;
        if (state.Replacement is { } newIndividual)
        {
            newBase = projector.ProjectEffective(newIndividual.Projection);
            if (newBase.Status != "partial" ||
                r.Command.ProposedRelationship?.CreatureOccurrenceId != newIndividual.Projection.OccurrenceId)
                return Fail("unresolved-creature", "The replacement must be an independently verified native individual.");
        }
        var relationship = NativeCompanionLifecycle.PlanIntegrated(state.Relationships, r.Command,
            NativeCompanionRecipientBinding.Facts(baseCreature), entitlements, state.CapacityGrants, authority,
            newBase is null ? null : NativeCompanionRecipientBinding.Facts(newBase), recovering);
        if (relationship.Status != "resolved" || relationship.State is null)
            return Fail(relationship.Status, relationship.Reason ?? "Relationship operation rejected.");

        // Rebind through the existing recipient resolver; never replay durable
        // learning or copy an old individual's permanent/equipment/temporary inputs.
        NativeCompanionBoundProjection Bind(NativeCompanionRelationshipState roster, NativeCompanionIndividualEvidence individual) =>
            NativeCompanionRecipientBinding.Project(catalog, state.CharacterId, state.CharacterRevision, roster,
                individual.Projection, state.Acquisitions, state.CapacityGrants);
        var priorBinding = acquisition ? null : Bind(state.Relationships, state.Individual);
        var before = acquisition ? baseCreature : priorBinding?.Creature;
        if ((!acquisition && priorBinding?.Status != "partial") || !HasState(state.Individual, before))
            return Fail("unresolved-individual-state", "Current native entitlements must match the existing individual health and resource state.");

        // Replacement also ends the prior individual's entitlement-derived
        // health/resource benefits. Never leave the old owner with stale
        // maxima or live pools just because the successor can receive them.
        // A source-specific entitlement-loss receiver is still required.
        if (replacing && !HasState(state.Individual, baseCreature))
            return Fail("entitlement-transition-unresolved",
                "Replacement requires explicit receiving of the departing individual's lost entitlements.");
        var individual = state.Replacement ?? state.Individual;
        var individualBefore = replacing ? newBase : before;
        if (!HasState(individual, individualBefore))
            return Fail("unresolved-individual-state", "Replacement requires its own independently established individual state.");
        var after = Bind(relationship.State, individual);
        var effective = operation == NativeCompanionLifecycleOperation.Release ? baseCreature : after.Creature;
        if (operation != NativeCompanionLifecycleOperation.Release && after.Status != "partial" ||
            effective is not { Status: "partial" } ||
            effective.Values.GetValueOrDefault("hit-points.maximum") is not { Status: "resolved", Value: int maximum } ||
            effective.Values.GetValueOrDefault("hit-dice.maximum")?.Status != "resolved" ||
            effective.Issues.Any(i => i.Code == "resource-entitlements-unresolved"))
            return Fail("unresolved-individual-state", "Proposed effective individual entitlements unresolved.");

        var empty = new Dictionary<string, int>(StringComparer.Ordinal);
        var healthTransition = NativeHealthResolution.ReceiveEntitlementIncrease(individual.Health,
            maximum, effective.HitDice, r.NewBalances?.HitDice ?? empty);
        if (healthTransition.Status != "resolved" || healthTransition.State is null)
            return Fail(healthTransition.Status, healthTransition.Reason ?? "Health entitlement change rejected.");
        var resourceTransition = NativeResourceResolution.ReceiveEntitlementIncrease(individual.Resources,
            effective.Resources, r.NewBalances?.Resources ?? empty);
        if (resourceTransition.Status != "resolved" || resourceTransition.Resources is null)
            return Fail(resourceTransition.Status, resourceTransition.Reason ?? "Resource entitlement change rejected.");
        var entitlementHealth = healthTransition.State != individual.Health ? healthTransition.State : null;
        var entitlementResources = individual.Resources.ToHashSet().SetEquals(resourceTransition.Resources)
            ? null : resourceTransition.Resources;
        if ((entitlementHealth is not null || entitlementResources is not null) && !acquisition && !replacing)
            return Fail("entitlement-transition-unresolved", "Separate explicitly authorized entitlement receiving is required.");
        if (entitlementResources is not null && individual.StateRevision == long.MaxValue)
            return Fail("stale-revision", "Individual state revision exhausted.");

        NativeHealthResult? recovery = null;
        if (r.Recovery is { } recoveryCommand)
        {
            recovery = NativeHealthResolution.Apply(state.Individual.Health, recoveryCommand, authority);
            if (recovery.Status != "resolved" || recovery.State is null)
                return Fail(recovery.Status, recovery.Reason ?? "Ordinary health procedure rejected.");
            // Actual zero-HP condition and magic consequences require their
            // existing composed receiver, not a bare HP-only update here.
            if (recovery.RecoveredFromZero)
                return Fail("receiver-required", "Receive recovery from zero through the existing condition and health settlement.");
        }

        var receipts = r.Recovery is { } h ? new[] { r.Command.EventId, h.EventId } : [r.Command.EventId];
        if (!authority.CanClaimReceipts(state, receipts))
            return Fail("duplicate-event", "Lifecycle or health receipt was already claimed.");
        var revisions = new List<NativeCombatExecutionRevision> {
            new("character", state.Relationships.CharacterId, state.CharacterRevision, state.CharacterRevision),
            new("companion-relationship", state.Relationships.CharacterId, state.Relationships.Revision, relationship.State.Revision),
            new("creature-state", r.Individual.OccurrenceId, state.Individual.StateRevision,
                !replacing && entitlementResources is not null ? state.Individual.StateRevision + 1 : state.Individual.StateRevision),
            new("health", r.Individual.OccurrenceId, state.Individual.Health.Revision,
                recovery?.State?.Revision ?? (!replacing ? entitlementHealth?.Revision : null) ?? state.Individual.Health.Revision)
        };
        if (state.Replacement is { } successor)
        {
            revisions.Add(new("creature-state", successor.Projection.OccurrenceId, successor.StateRevision,
                entitlementResources is not null ? successor.StateRevision + 1 : successor.StateRevision));
            revisions.Add(new("health", successor.Projection.OccurrenceId, successor.Health.Revision,
                entitlementHealth?.Revision ?? successor.Health.Revision));
        }
        var candidate = new NativeCompanionLifecycleReceivingPlan("ready-for-owner-commit", relationship.State,
            operation == NativeCompanionLifecycleOperation.Release ? null : after?.Creature, after?.Grants, recovery,
            replacing || operation == NativeCompanionLifecycleOperation.Release ? r.Individual.OccurrenceId : null,
            Array.AsReadOnly(receipts), revisions.AsReadOnly(), EntitlementHealth: entitlementHealth,
            EntitlementResources: entitlementResources);
        return authority.CanReceiveAtomically(catalog, state, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Lifecycle, procedure costs and all applicable owners must receive atomically.");
    }
}
