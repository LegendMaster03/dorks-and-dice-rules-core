using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeCreatureElectiveSelection(string EventId,string BindingOccurrenceId,string OpportunityId,string OptionId);
public sealed record NativeCreatureElectiveScope(NativeCreatureFoundationScope Individual,long HealthRevision,string EventId);
public sealed record NativeCreatureElectiveEvidence(NativeCreatureElectiveScope Scope,NativeCreatureAdvancementEvidence Current,
    NativeHealthState Health,IReadOnlyList<NativeResource> Resources,NativeCreatureElectiveSelection Selection,
    IReadOnlyList<string> AcceptedEventIds,IReadOnlyList<string> ConsumedOpportunityIds,
    NativeHealthResolution.EntitlementLoss? HealthLoss = null,
    IReadOnlyDictionary<string, int?>? ResourceLoss = null,
    NativeCompanionNewEntitlementBalances? NewBalances = null);

/// <summary>Same elective receipt staged through the full roster transaction.</summary>
public sealed record NativeCompanionElectiveReceivingRequest(string RulesetId, string Fingerprint,
    long ExpectedCharacterRevision, long ExpectedRelationshipRevision,
    NativeCompanionIndividualRevision Individual, NativeCreatureElectiveSelection Selection,
    IReadOnlyList<string> AcceptedEventIds, IReadOnlyList<string> ConsumedOpportunityIds,
    IReadOnlyList<NativeCompanionIndividualRevision>? OtherIndividualRevisions = null,
    IReadOnlyList<NativeCompanionRecipientSelection>? Selections = null,
    NativeCompanionEntitlementLoss? Loss = null,
    NativeCompanionNewEntitlementBalances? NewBalances = null);

/// <summary>The existing owner restores complete acquisition history including
/// inactive receipts, verifies costs and actual opportunity, and receives all
/// effects atomically. Maintained companion choices require full roster receiving.</summary>
public interface INativeCreatureElectiveReceivingAuthority
{
    NativeCreatureElectiveEvidence? Load(NativeCreatureElectiveScope scope);
    bool AuthorizesAcquisition(NativeCatalogSnapshot catalog,NativeCreatureElectiveEvidence evidence);
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog,NativeCreatureElectiveEvidence evidence,NativeCreatureAdvancementTransitionPlan candidate);
}

public static class NativeCreatureElectiveReceiving
{
    public static NativeCreatureAdvancementTransitionPlan PlanOwnerLoaded(NativeCatalogSnapshot catalog,
        NativeCreatureElectiveScope scope,INativeCreatureElectiveReceivingAuthority authority)
    {
        NativeCreatureAdvancementTransitionPlan Fail(string status,string reason) => new(status,Reason:reason);
        if (scope is null || scope.Individual is not { } individual || authority is null ||
            individual.OwnerId == Guid.Empty || individual.StateRevision is < 0 or >= long.MaxValue - 1 ||
            scope.HealthRevision < 0 || !NativeCreatureAdvancement.Id(scope.EventId) ||
            individual.RulesetId != catalog.RulesetId || individual.Fingerprint != catalog.Fingerprint ||
            !NativeCreatureAdvancement.Id(individual.DefinitionId) || !NativeCreatureAdvancement.Id(individual.OccurrenceId))
            return Fail("invalid-input","Exact current individual and event required.");
        if (authority.Load(scope) is not { } e || e.Scope != scope || e.Current is not { } current ||
            current.Scope != individual || e.Selection is null || e.Selection.EventId != scope.EventId ||
            e.Health is null || e.Health.Revision != scope.HealthRevision || e.Resources is null)
            return Fail("stale-revision","Actual current individual and acquisition history required.");
        var before = NativeCreatureAdvancement.ProjectEvidence(catalog,individual,current);
        if (before.Status != "partial" || before.Sources is null ||
            before.Sources.Any(s => s.Retirement is null && s.Authority is not
                (NativeCreatureAdvancementAuthorityKind.IndependentCreature or NativeCreatureAdvancementAuthorityKind.SynchronizedProgression)) ||
            !NativeCreatureEntitlementSettlement.Matches(current.Projection,e.Health,e.Resources,before.Creature))
            return Fail("integrated-receiver-required","Resolved independent individual required; other sources use the owning transaction.");
        var next = NativeCreatureElectives.Stage(catalog,current,e.Selection,e.AcceptedEventIds,e.ConsumedOpportunityIds,out var status);
        if (next is null) return Fail(status,"Elective opportunity, prior choices or receipt unavailable.");
        if (!authority.AuthorizesAcquisition(catalog,e))
            return Fail("unauthorized","Existing acquisition owner did not verify the opportunity and costs.");
        var projected = NativeCreatureAdvancement.ProjectEvidence(catalog,next.Scope,next);
        var settlement = NativeCreatureEntitlementSettlement.Receive(current.Projection,individual.StateRevision,
            e.Health,e.Resources,projected.Creature,e.NewBalances?.HitDice,e.NewBalances?.Resources,e.HealthLoss,e.ResourceLoss);
        if (settlement.Status != "resolved") return Fail(settlement.Status,settlement.Reason ?? "Entitlement settlement rejected.");
        var candidate = new NativeCreatureAdvancementTransitionPlan("ready-for-owner-commit",next,projected.Creature,
            settlement.Health,settlement.Resources,
            new NativeCombatExecutionRevision[] {
                new("creature-state",individual.OccurrenceId,individual.StateRevision,next.Scope.StateRevision),
                new("health",individual.OccurrenceId,scope.HealthRevision,settlement.Health?.Revision ?? scope.HealthRevision)
            }.Concat((projected.SynchronizationDependencies ?? []).Select(d => d.ReadRevision)).ToArray(),scope.EventId);
        return authority.CanReceiveAtomically(catalog,e,candidate) ? candidate :
            Fail("owner-transaction-unavailable","Elective receipt, costs and individual state require atomic receiving.");
    }
}
