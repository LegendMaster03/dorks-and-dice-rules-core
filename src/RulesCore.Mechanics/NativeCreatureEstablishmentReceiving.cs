using RulesCore.Content;

namespace RulesCore.Mechanics;

public enum NativeCreatureEstablishmentOperation { Create, Transform }

// For creation the scope identifies a proposed, never-used occurrence at
// revision zero. Transformation identifies an existing occurrence and
// requires its actual health revision.
public sealed record NativeCreatureEstablishmentScope(NativeCreatureFoundationScope Individual,
    string EventId, NativeCreatureEstablishmentOperation Operation, long? HealthRevision = null);

public sealed record NativeCreatureEstablishmentEvidence(NativeCreatureEstablishmentScope Scope,
    NativeCreatureAdvancementEvidence Next,
    NativeCreatureAdvancementEvidence? Prior = null,
    NativeHealthState? Health = null, IReadOnlyList<NativeResource>? Resources = null,
    int? InitialHitPoints = null, IReadOnlyDictionary<string, int>? NewHitDice = null,
    IReadOnlyDictionary<string, int>? NewResources = null,
    NativeHealthResolution.EntitlementLoss? HealthLoss = null,
    IReadOnlyDictionary<string, int?>? ResourceLoss = null,
    IReadOnlyDictionary<string, int>? IncreasedHitDice = null);

public sealed record NativeCreatureEstablishmentPlan(string Status,
    NativeCreatureAdvancementEvidence? Individual = null, NativeEffectiveCreatureProjection? Creature = null,
    NativeHealthState? Health = null, IReadOnlyList<NativeResource>? Resources = null,
    IReadOnlyList<NativeCombatExecutionRevision>? Revisions = null, string? NewReceiptId = null,
    bool RequiresUnusedOccurrence = false, string? Reason = null, bool Committed = false);

/// <summary>Adapter to the existing individual/acquisition, health and
/// resource transaction. For creation verify the occurrence has never been
/// established (including retired/dismissed individuals). For transformation
/// restore exact prior applied foundation and authorize the specific change
/// and every balance disposition. Both require complete current character
/// history, source applicability, anatomy, costs and receipt verification.
/// This standalone operation must not omit maintained-relationship effects;
/// if a relationship transition is required, the owning transaction must
/// stage that composition rather than receiving this subset independently.
/// No state is written by the predicates.</summary>
public interface INativeCreatureEstablishmentAuthority
{
    NativeCreatureEstablishmentEvidence? Load(NativeCreatureEstablishmentScope scope);
    bool IsUnusedOccurrence(NativeCreatureFoundationScope individual);
    bool AuthorizesEstablishment(NativeCatalogSnapshot catalog, NativeCreatureEstablishmentEvidence evidence);
    bool CanClaimReceipt(NativeCreatureEstablishmentEvidence evidence, string eventId);
    // Existing source owner verifies the exact actual synchronized
    // subject and current revision for a newly established individual.
    bool AuthorizesSynchronizedEstablishment(NativeCatalogSnapshot catalog, NativeCreatureEstablishmentEvidence evidence,
        IReadOnlyList<NativeCreatureSynchronizationDependency> dependencies) => false;
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCreatureEstablishmentEvidence evidence,
        NativeCreatureEstablishmentPlan candidate);
}

public static class NativeCreatureEstablishmentReceiving
{
    private static bool Id(string? value) => value is { Length: > 0 and <= 160 } &&
        value == value.Trim() && !value.Any(char.IsControl);

    public static NativeCreatureEstablishmentPlan PlanOwnerLoaded(NativeCatalogSnapshot catalog,
        NativeCreatureEstablishmentScope scope, INativeCreatureEstablishmentAuthority authority) =>
        PlanCore(catalog, scope, authority, false);

    // Internal staging is restricted to the compound lifecycle receiver.
    // All source, unused identity and receipt checks still apply; the
    // combined existing lifecycle gate receives the complete candidate.
    internal static NativeCreatureEstablishmentPlan StageCreation(NativeCatalogSnapshot catalog,
        NativeCreatureEstablishmentScope scope, INativeCreatureEstablishmentAuthority authority) =>
        scope?.Operation == NativeCreatureEstablishmentOperation.Create
            ? PlanCore(catalog, scope, authority, true)
            : new("invalid-input", Reason: "Compound creation requires a fresh occurrence.");

    // The maintained roster receiver computes both projections with the
    // actual recipient contributions, then stages the same transformation.
    // Only this internal path may substitute roster-composed projections.
    internal static NativeCreatureEstablishmentPlan StageTransformation(NativeCatalogSnapshot catalog,
        NativeCreatureEstablishmentEvidence evidence, INativeCreatureEstablishmentAuthority authority,
        NativeEffectiveCreatureProjection prior, NativeEffectiveCreatureProjection next) =>
        evidence.Scope.Operation == NativeCreatureEstablishmentOperation.Transform
            ? PlanCore(catalog, evidence.Scope, authority, true, evidence, prior, next)
            : new("invalid-input", Reason: "Maintained transformation requires an existing occurrence.");

    private static NativeCreatureEstablishmentPlan PlanCore(NativeCatalogSnapshot catalog,
        NativeCreatureEstablishmentScope scope, INativeCreatureEstablishmentAuthority authority, bool compound,
        NativeCreatureEstablishmentEvidence? loaded = null, NativeEffectiveCreatureProjection? composedPrior = null,
        NativeEffectiveCreatureProjection? composedNext = null)
    {
        NativeCreatureEstablishmentPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (scope is null || scope.Individual is not { } individual || authority is null ||
            !Enum.IsDefined(scope.Operation) || individual.OwnerId == Guid.Empty ||
            individual.StateRevision is < 0 or >= long.MaxValue - 1 || !Id(scope.EventId) ||
            !Id(individual.OccurrenceId) || !Id(individual.DefinitionId) ||
            individual.RulesetId != catalog.RulesetId || individual.Fingerprint != catalog.Fingerprint)
            return Fail("invalid-input", "Exact establishment operation and individual scope required.");
        bool create = scope.Operation == NativeCreatureEstablishmentOperation.Create;
        if (create ? individual.StateRevision != 0 || scope.HealthRevision is not null :
            scope.HealthRevision is null or < 0)
            return Fail("invalid-input", "Fresh occurrence or exact existing health revision required.");
        if ((loaded ?? authority.Load(scope)) is not { } evidence || evidence.Scope != scope ||
            evidence.Next is not { } next || next.Scope != (create ? individual :
                individual with { StateRevision = individual.StateRevision + 1 }) ||
            next.Establishment != (create ? NativeCreatureFoundationEstablishment.ProgressionGovernedCreation :
                NativeCreatureFoundationEstablishment.ProgressionGovernedTransformation))
            return Fail("stale-revision", "Exact prospective governed foundation required.");
        if (create && (evidence.Prior is not null || evidence.Health is not null || evidence.Resources is not null ||
            evidence.HealthLoss is not null || evidence.ResourceLoss is not null || evidence.IncreasedHitDice is not null))
            return Fail("invalid-input", "Creation cannot replace any existing state.");
        if (create && !authority.IsUnusedOccurrence(individual))
            return Fail("occurrence-already-established", "Creation cannot reuse an existing or retired individual.");
        if (!create && (evidence.Prior is not { } p || p.Scope != individual ||
            p.Establishment != NativeCreatureFoundationEstablishment.Ordinary ||
            p.Projection != next.Projection || evidence.Health is null ||
            evidence.Health.Revision != scope.HealthRevision || evidence.Resources is null ||
            evidence.InitialHitPoints is not null))
            return Fail("stale-revision", "Transformation needs actual ordinary individual state, without replacing its other inputs.");
        if (!NativeCreatureElectives.RetainsReceipts(evidence.Prior?.Sources ?? [], next.Sources) ||
            !NativeCreatureElectives.RetainsInactive(evidence.Prior?.Sources ?? [], next.Sources))
            return Fail("elective-transition-required", "Establishment cannot implicitly acquire or change elective receipts.");
        var proposed = NativeCreatureAdvancement.ProjectEvidence(catalog, next.Scope, next);
        if (proposed.Status != "partial" || proposed.Creature is not { Status: "partial" } canonical ||
            proposed.Sources is not { } sources ||
            sources.Any(s => s.Suspended || !create && s.Authority == NativeCreatureAdvancementAuthorityKind.SynchronizedProgression))
            return Fail("unresolved-establishment", "Canonical governed foundation and authorized sources required.");
        var dependencies = proposed.SynchronizationDependencies ?? [];
        if (dependencies.Count != 0 && !authority.AuthorizesSynchronizedEstablishment(catalog, evidence, dependencies))
            return Fail("unauthorized", "Existing owner did not verify the exact current synchronized establishment source.");
        var effective = composedNext ?? canonical;
        var request = next.Projection;
        if (effective.Status != "partial" || effective.DefinitionId != request.DefinitionId ||
            effective.OccurrenceId != request.OccurrenceId ||
            effective.Values.GetValueOrDefault("hit-points.maximum") is not { Status: "resolved", Value: int maximum } ||
            effective.Values.GetValueOrDefault("hit-dice.maximum")?.Status != "resolved" ||
            effective.Issues.Any(i => i.Code == "resource-entitlements-unresolved"))
            return Fail("unresolved-individual-state", "Exact health and resource entitlement coverage required.");
        var revisions = new List<NativeCombatExecutionRevision>();
        var histories = next.Characters.ToDictionary(c => c.CharacterId, c => c.CharacterRevision);
        foreach (var (character, revision) in histories)
            revisions.Add(new("character", character.ToString("D"), revision, revision));
        revisions.AddRange(dependencies.Select(d => d.ReadRevision));

        NativeHealthState? health;
        IReadOnlyList<NativeResource>? resources;
        if (create)
        {
            if (evidence.InitialHitPoints is not int hp || hp <= 0 || hp > maximum ||
                evidence.NewHitDice is not { } initialDice ||
                initialDice.Count != effective.HitDice.Count ||
                effective.HitDice.Any(p => !initialDice.TryGetValue(p.OccurrenceId, out int balance) ||
                    balance < 0 || balance > p.Maximum))
                return Fail("initial-balance-required", "Every initial health and Hit Die balance must be explicit and bounded.");
            health = new(individual.OccurrenceId, 0, maximum, hp, null, false, false,
                effective.HitDice.Select(p => new NativeHitDiePool(p, initialDice[p.OccurrenceId])).ToArray());
            var initialResources = NativeResourceResolution.ReceiveEntitlementChange([], effective.Resources,
                evidence.NewResources ?? new Dictionary<string, int>(), null);
            if (initialResources.Status != "resolved" || initialResources.Resources is null)
                return Fail(initialResources.Status, initialResources.Reason ?? "Initial resource balances unresolved.");
            resources = initialResources.Resources;
            if (!NativeCreatureEntitlementSettlement.Matches(request, health, resources, effective))
                return Fail("unresolved-individual-state", "New individual's initial state is inconsistent.");
            // No fictitious prior revision is used. The owner receives the
            // explicit unused-occurrence requirement atomically.
        }
        else
        {
            var previous = evidence.Prior!;
            var before = NativeCreatureAdvancement.ProjectEvidence(catalog, individual, previous);
            if (before.Sources is not { } priorSources || before.Status != "partial" ||
                priorSources.Any(s => s.Authority == NativeCreatureAdvancementAuthorityKind.SynchronizedProgression || s.Suspended) ||
                previous.Characters.Any(c => !histories.TryGetValue(c.CharacterId, out var revision) || revision != c.CharacterRevision) ||
                !NativeCreatureEntitlementSettlement.Matches(request, evidence.Health!, evidence.Resources!, composedPrior ?? before.Creature))
                return Fail("unresolved-individual-state", "Actual prior individual and unchanged character dependency revisions required.");
            // An existing earned development source must survive unchanged.
            // The transformation is not permission to remove another benefit.
            foreach (var source in priorSources)
                if (!sources.Any(s => s.DefinitionId == source.DefinitionId && s.OccurrenceId == source.OccurrenceId &&
                    s.Authority == source.Authority && s.SubjectId == source.SubjectId &&
                    s.Acquisition == source.Acquisition && s.CurrentMilestone == source.CurrentMilestone))
                    return Fail("advancement-transition-required", "Existing development may not be removed or changed implicitly.");
            // New eligibility referencing the established foundation is also
            // checked against the pre-transformation ordinary foundation.
            var clean = new NativeEffectiveCreatureRequest(individual.RulesetId, individual.Fingerprint,
                individual.DefinitionId, individual.OccurrenceId, []);
            var oldFoundation = NativeEffectiveCreature.Resolve(catalog, clean);
            foreach (var source in sources.Where(s => !priorSources.Any(p => p.OccurrenceId == s.OccurrenceId)))
            {
                var definition = NativeCreatureAdvancement.Read(catalog, source.DefinitionId);
                if (definition is null || (definition.Eligibility ?? []).Any(r =>
                    r.ReferencePoint == NativeCreatureAdvancementReferencePoint.EstablishedFoundation &&
                    (oldFoundation.Status != "partial" ||
                     NativeCompanionRelationships.Evaluate(r.Predicate, NativeCompanionRecipientBinding.Facts(oldFoundation)) !=
                        NativeCompanionEligibilityStatus.Eligible)))
                    return Fail("ineligible-prior-foundation", "The established individual must qualify before transformation.");
            }
            var priorHealth = evidence.Health!;
            var priorResources = evidence.Resources!;
            var removed = priorHealth.HitDice.Where(p => !effective.HitDice.Any(e =>
                e.OccurrenceId == p.Entitlement.OccurrenceId)).ToArray();
            var added = effective.HitDice.Where(p => !priorHealth.HitDice.Any(e =>
                e.Entitlement.OccurrenceId == p.OccurrenceId)).ToArray();
            // A replacement pool is not a fresh rest. Preserve the spent
            // capacity of removed pools, allowing only net new capacity
            // to become available. More specialized conversion needs its
            // own explicitly authorized owner procedure.
            long unavailable = removed.Sum(p => (long)p.Entitlement.Maximum - p.Remaining);
            long maximumNew = added.Sum(p => (long)p.Maximum);
            long initialNew = (evidence.NewHitDice ?? new Dictionary<string, int>()).Values.Sum(v => (long)v);
            if (removed.Length > 0 && initialNew > Math.Max(0L, maximumNew - unavailable))
                return Fail("retained-balance-required", "Transformation may not replenish previously spent replacement dice.");
            var settlement = NativeCreatureEntitlementSettlement.Receive(request, individual.StateRevision,
                priorHealth, priorResources, effective, evidence.NewHitDice, evidence.NewResources,
                evidence.HealthLoss, evidence.ResourceLoss, evidence.IncreasedHitDice);
            if (settlement.Status != "resolved")
                return Fail(settlement.Status, settlement.Reason ?? "Transformation balance disposition unresolved.");
            health = settlement.Health ?? priorHealth;
            resources = settlement.Resources ?? priorResources;
            revisions.Add(new("creature-state", individual.OccurrenceId, individual.StateRevision, next.Scope.StateRevision));
            revisions.Add(new("health", individual.OccurrenceId, priorHealth.Revision, health.Revision));
        }
        if (!authority.AuthorizesEstablishment(catalog, evidence))
            return Fail("unauthorized", "The existing owner did not authorize the establishment, source and balance disposition.");
        if (!authority.CanClaimReceipt(evidence, scope.EventId))
            return Fail("duplicate-event", "Establishment receipt already claimed.");
        var candidate = new NativeCreatureEstablishmentPlan("ready-for-owner-commit", next, effective, health, resources,
            revisions.AsReadOnly(), scope.EventId, RequiresUnusedOccurrence: create);
        return compound || authority.CanReceiveAtomically(catalog, evidence, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Individual, source dependencies, health, resources and receipt require atomic receiving.");
    }
}
