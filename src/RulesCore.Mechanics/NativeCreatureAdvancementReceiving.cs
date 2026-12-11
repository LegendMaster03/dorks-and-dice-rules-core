using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeCreatureAdvancementTransitionScope(NativeCreatureFoundationScope Individual,
    long HealthRevision, string EventId);

/// <summary>Existing owner-loaded before/after evidence and explicit balance
/// dispositions. The candidate is for the same established individual; it
/// is neither a creation, transformation, nor a relationship transition.</summary>
public sealed record NativeCreatureAdvancementTransitionEvidence(NativeCreatureAdvancementTransitionScope Scope,
    NativeCreatureAdvancementEvidence Prior, NativeCreatureAdvancementEvidence Next,
    NativeHealthState Health, IReadOnlyList<NativeResource> Resources,
    IReadOnlyDictionary<string, int>? NewHitDice = null,
    IReadOnlyDictionary<string, int>? IncreasedHitDice = null,
    IReadOnlyDictionary<string, int>? NewResources = null,
    NativeHealthResolution.EntitlementLoss? HealthLoss = null,
    IReadOnlyDictionary<string, int?>? ResourceLoss = null,
    NativeCreatureSynchronizedBindingChange? SynchronizationBinding = null);

public sealed record NativeCreatureAdvancementTransitionPlan(string Status,
    NativeCreatureAdvancementEvidence? Next = null, NativeEffectiveCreatureProjection? Creature = null,
    NativeHealthState? Health = null, IReadOnlyList<NativeResource>? Resources = null,
    IReadOnlyList<NativeCombatExecutionRevision>? Revisions = null, string? NewReceiptId = null,
    string? Reason = null, bool Committed = false);

/// <summary>Adapter implemented by the existing individual/acquisition
/// transaction owner. Restore actual applied progression and authorized
/// prospective evidence, verify no relationship-dependent entitlements
/// requiring roster receiving, verify the milestone/receipt opportunity,
/// costs, unchanged individual identity, settlement and all current read
/// revisions. The existing receipt owner checks replay. Return a detached
/// candidate, then commit it and its receipt atomically in the existing
/// transaction. No new persistence owner or authentication protocol.</summary>
public interface INativeCreatureAdvancementReceivingAuthority
{
    NativeCreatureAdvancementTransitionEvidence? Load(NativeCreatureAdvancementTransitionScope scope);
    bool AuthorizesTransition(NativeCatalogSnapshot catalog, NativeCreatureAdvancementTransitionEvidence evidence);
    bool CanClaimReceipt(NativeCreatureAdvancementTransitionEvidence evidence, string eventId);
    // Verify the actual previously applied external milestones and the
    // authoritative current milestones for these same exact subjects.
    // A legacy independent owner does not implicitly authorize sync.
    bool AuthorizesSynchronization(NativeCatalogSnapshot catalog, NativeCreatureAdvancementTransitionEvidence evidence,
        IReadOnlyList<NativeCreatureSynchronizationDependency> prior,
        IReadOnlyList<NativeCreatureSynchronizationDependency> current) => false;
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCreatureAdvancementTransitionEvidence evidence,
        NativeCreatureAdvancementTransitionPlan candidate);
}

public static class NativeCreatureAdvancementReceiving
{
    private static bool Id(string? value) => value is { Length: > 0 and <= 160 } &&
        value == value.Trim() && !value.Any(char.IsControl);

    /// <summary>Same established individual, outside maintained roster
    /// receiving. Independently owned and explicitly authorized external
    /// synchronized progression use the same settlement and receipt owner.
    /// Active relationship-dependent effects require the roster receiver.</summary>
    public static NativeCreatureAdvancementTransitionPlan PlanOwnerLoaded(NativeCatalogSnapshot catalog,
        NativeCreatureAdvancementTransitionScope scope, INativeCreatureAdvancementReceivingAuthority authority)
    {
        NativeCreatureAdvancementTransitionPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (scope is null || scope.Individual is not { } individual || authority is null ||
            individual.OwnerId == Guid.Empty || individual.StateRevision is < 0 or >= long.MaxValue - 1 ||
            scope.HealthRevision < 0 || !Id(scope.EventId) || !Id(individual.OccurrenceId) ||
            !Id(individual.DefinitionId) || individual.RulesetId != catalog.RulesetId ||
            individual.Fingerprint != catalog.Fingerprint)
            return Fail("invalid-input", "Exact current individual, health revision and receipt required.");
        if (authority.Load(scope) is not { } e || e.Scope != scope ||
            e.Prior is null || e.Next is null || e.Prior.Scope != individual ||
            e.Next.Scope != individual with { StateRevision = individual.StateRevision + 1 } ||
            e.Prior.Projection is not { } request || e.Next.Projection != request ||
            e.Prior.Establishment != e.Next.Establishment ||
            e.Health is null || e.Health.OwnerId != individual.OccurrenceId || e.Health.Revision != scope.HealthRevision ||
            e.Resources is null)
            return Fail("stale-revision", "Exact prior and prospective same-individual evidence required.");
        // Character-derived development still requires its owning
        // character transaction; an external synchronized milestone is
        // a distinct read dependency, never the individual's own revision.
        bool Local(NativeCreatureAdvancementEvidence evidence) =>
            evidence.Characters is { Count: 0 } && evidence.Sources is not null &&
            evidence.Sources.All(s => s is not null && (s.Retirement is not null ||
                s.CharacterId is null && s.CharacterAcquisition is null && s.Milestone is not null &&
                NativeCreatureAdvancement.Read(catalog, s.DefinitionId)?.Authority is
                    (NativeCreatureAdvancementAuthorityKind.IndependentCreature or NativeCreatureAdvancementAuthorityKind.SynchronizedProgression)));
        if (!NativeCreatureElectives.RetainsReceipts(e.Prior.Sources, e.Next.Sources))
            return Fail("elective-transition-required", "Progression cannot acquire or change elective receipts implicitly.");
        if (!Local(e.Prior) || !Local(e.Next) ||
            !NativeCreatureAdvancement.RetainsRetired(e.Prior.Sources, e.Next.Sources))
            return Fail("integrated-receiver-required", "External progression authority requires the owning transaction.");
        var prior = NativeCreatureAdvancement.ProjectEvidence(catalog, individual, e.Prior);
        var next = NativeCreatureAdvancement.ProjectEvidence(catalog, e.Next.Scope, e.Next);
        if (prior.Status != "partial" || next.Status != "partial" ||
            prior.Sources is null || next.Sources is null ||
            !NativeCreatureEntitlementSettlement.Matches(request, e.Health, e.Resources, prior.Creature))
            return Fail("unresolved-individual-state", "Actual saved entitlements and authorized independent progression required.");
        var oldDependencies = prior.SynchronizationDependencies ?? [];
        var currentDependencies = next.SynchronizationDependencies ?? [];
        bool synchronized = oldDependencies.Count != 0 || currentDependencies.Count != 0;
        if (e.SynchronizationBinding is { } binding)
        {
            // A departing external source remains a current read dependency
            // for this explicit operation. A stale applied milestone must be
            // reconciled first; removal is not a way around owner verification.
            if (!NativeCreatureSynchronization.TryBindingTransition(catalog, e.Prior, e.Next, binding) ||
                NativeCreatureSynchronization.Dependencies(catalog, [e.Prior, e.Next]) is not { } bindingReads)
                return Fail("synchronization-transition-unresolved", "Exact additive binding change and unchanged peer sources required.");
            currentDependencies = bindingReads;
            if (!authority.AuthorizesSynchronization(catalog, e, oldDependencies, currentDependencies))
                return Fail("unauthorized", "Existing owner did not verify actual external source, binding history and costs.");
        }
        else if (synchronized)
        {
            // A sync update cannot invent/remove a binding, change its
            // authority or also perform independently earned development.
            if (!NativeCreatureSynchronization.TryTransition(catalog, e.Prior, e.Next, out bool advanced))
                return Fail("synchronization-transition-unresolved", "Exact retained sources and monotonic external revisions required.");
            if (!advanced) return Fail("no-advancement-change", "No new authoritative synchronized revision.");
            if (!authority.AuthorizesSynchronization(catalog, e, oldDependencies, currentDependencies))
                return Fail("unauthorized", "Existing owner did not verify applied and current synchronized progression.");
        }
        else
        {
            // Independent milestone receiving must not implicitly establish a
            // different foundation or remove a capability restriction by
            // introducing, removing or substituting a nonadditive binding.
            var priorKeys = prior.Sources.Select(s => (s.DefinitionId, s.OccurrenceId)).ToHashSet();
            var nextKeys = next.Sources.Select(s => (s.DefinitionId, s.OccurrenceId)).ToHashSet();
            if (priorKeys.Except(nextKeys).Concat(nextKeys.Except(priorKeys)).Any(k =>
                NativeCreatureAdvancement.Read(catalog, k.DefinitionId) is not { } definition ||
                !NativeCreatureAdvancement.HasOnlyAdditiveContributions(definition)))
                return Fail("advancement-transition-required", "Nonadditive source disposition requires its owning procedure.");
            if (prior.Sources.Select(s => (s.DefinitionId, s.OccurrenceId, s.CurrentMilestone)).ToHashSet()
                .SetEquals(next.Sources.Select(s => (s.DefinitionId, s.OccurrenceId, s.CurrentMilestone))))
                return Fail("no-advancement-change", "No changed applied progression or binding.");
        }
        if (!NativeCreatureElectives.ReconcilesInactive(e.Prior, e.Next, e.Health, e.Resources,
            e.NewHitDice, e.NewResources))
            return Fail("retained-balance-required", "Inactive elective balances must be exactly retained or restored.");
        if (!authority.AuthorizesTransition(catalog, e))
            return Fail("unauthorized", "Existing individual/acquisition owner did not authorize the transition.");
        var settlement = NativeCreatureEntitlementSettlement.Receive(request, individual.StateRevision,
            e.Health, e.Resources, next.Creature, e.NewHitDice, e.NewResources,
            e.HealthLoss, e.ResourceLoss, e.IncreasedHitDice);
        if (settlement.Status != "resolved")
            return Fail(settlement.Status, settlement.Reason ?? "Entitlement settlement rejected.");
        if (!authority.CanClaimReceipt(e, scope.EventId))
            return Fail("duplicate-event", "The existing receipt owner refused this event.");
        var candidate = new NativeCreatureAdvancementTransitionPlan("ready-for-owner-commit", e.Next,
            next.Creature, settlement.Health, settlement.Resources,
            new NativeCombatExecutionRevision[] {
                new("creature-state", individual.OccurrenceId, individual.StateRevision, e.Next.Scope.StateRevision),
                new("health", individual.OccurrenceId, e.Health.Revision, settlement.Health?.Revision ?? e.Health.Revision)
            }.Concat(currentDependencies.Select(d => d.ReadRevision)).ToArray(),
            scope.EventId);
        return authority.CanReceiveAtomically(catalog, e, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "The existing owner could not receive the whole transition and receipt.");
    }
}
