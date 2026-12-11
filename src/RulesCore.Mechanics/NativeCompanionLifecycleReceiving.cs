using RulesCore.Content;

namespace RulesCore.Mechanics;

// Read dependencies supplied by the actual individual, health, condition,
// equipment and resource owners. No state is stored by the Companion System.
public sealed record NativeCompanionIndividualEvidence(NativeEffectiveCreatureRequest Projection,
    long StateRevision, NativeHealthState Health, IReadOnlyList<NativeResource> Resources,
    NativeCreatureAdvancementEvidence? Advancement = null);

public sealed record NativeCompanionIndividualRevision(string OccurrenceId, long StateRevision, long HealthRevision);

public sealed record NativeCompanionLifecycleReceivingState(Guid CharacterId, long CharacterRevision,
    NativeCompanionRelationshipState Relationships,
    IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> Acquisitions,
    IReadOnlyList<NativeCompanionCapacityGrant> CapacityGrants,
    NativeCompanionIndividualEvidence Individual, NativeCompanionIndividualEvidence? Replacement = null,
    IReadOnlyList<NativeCompanionIndividualEvidence>? OtherIndividuals = null,
    NativeCombatHealthExecutionState? CombatRecoveryState = null,
    NativeCompanionStatisticTimingEvidence? StatisticTiming = null,
    long? CombatRecoveryMappingRevision = null);

public sealed record NativeCompanionLifecycleReceivingRequest(string RulesetId, string Fingerprint,
    long ExpectedCharacterRevision, NativeCompanionIndividualRevision Individual,
    NativeCompanionLifecycleCommand Command, NativeCompanionIndividualRevision? Replacement = null,
    NativeHealthCommand? Recovery = null, NativeCompanionNewEntitlementBalances? NewBalances = null,
    IReadOnlyList<NativeCompanionIndividualRevision>? OtherIndividualRevisions = null,
    IReadOnlyList<NativeCompanionRecipientSelection>? PriorSelections = null,
    IReadOnlyList<NativeCompanionRecipientSelection>? NextSelections = null,
    NativeCompanionEntitlementLoss? DepartingLoss = null,
    NativeCombatHealthExecutionRequest? CombatRecovery = null,
    NativeCombatTargetContext? CombatRecoveryMapping = null,
    IReadOnlyList<string>? RetainedIncomingAdvancementBindings = null,
    IReadOnlyList<NativeCompanionDepartingAdvancementDisposition>? DepartingAdvancement = null);

public enum NativeCompanionDepartingAdvancementOperation { Retain, Remove }
public sealed record NativeCompanionDepartingAdvancementDisposition(string BindingOccurrenceId,
    NativeCompanionDepartingAdvancementOperation Operation);

/// <summary>Explicit same-individual foundation transformation; no new relationship,
/// acquisition, recipient selection or fresh occurrence is created.</summary>
public sealed record NativeCompanionTransformationReceivingRequest(string RulesetId, string Fingerprint,
    string EventId, long ExpectedCharacterRevision, long ExpectedRelationshipRevision,
    NativeCompanionIndividualRevision Individual, NativeCreatureEstablishmentScope Transformation,
    IReadOnlyList<NativeCompanionIndividualRevision>? OtherIndividualRevisions = null,
    IReadOnlyList<NativeCompanionRecipientSelection>? Selections = null);

public sealed record NativeCompanionNewEntitlementBalances(IReadOnlyDictionary<string, int> HitDice,
    IReadOnlyDictionary<string, int> Resources);

// Exact dispositions for the departing individual, not transferable balances.
public sealed record NativeCompanionEntitlementLoss(NativeHealthResolution.EntitlementLoss? Health,
    IReadOnlyDictionary<string, int?>? Resources);

// An ordinary advancement has already been independently committed by its
// existing owner. Reconcile the actual prior and newly restored receipts
// against the same individual; no companion level or choice is acquired here.
public sealed record NativeCompanionAdvancementReceivingRequest(string RulesetId, string Fingerprint,
    string EventId, long PreviousCharacterRevision, long ExpectedCharacterRevision,
    long ExpectedRelationshipRevision, NativeCompanionIndividualRevision Individual,
    IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> PriorAcquisitions,
    NativeCompanionNewEntitlementBalances? NewBalances = null,
    IReadOnlyList<NativeCompanionIndividualRevision>? OtherIndividualRevisions = null,
    IReadOnlyList<NativeCompanionRecipientSelection>? PriorSelections = null,
    IReadOnlyList<NativeCompanionRecipientSelection>? NextSelections = null,
    IReadOnlyDictionary<string, NativeCompanionNewEntitlementBalances>? OtherNewBalances = null,
    IReadOnlyList<NativeCreatureAdvancementEvidence>? NextAdvancements = null,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>>? IncreasedHitDice = null);

// Same actual maintained roster, no character acquisition, independent
// milestone, relationship or recipient selection change. The existing
// external progression owner has already established its current revision.
public sealed record NativeCompanionSynchronizationReceivingRequest(string RulesetId, string Fingerprint,
    string EventId, long ExpectedCharacterRevision, long ExpectedRelationshipRevision,
    NativeCompanionIndividualRevision Individual, IReadOnlyList<NativeCreatureAdvancementEvidence> NextAdvancements,
    IReadOnlyList<NativeCompanionIndividualRevision>? OtherIndividualRevisions = null,
    IReadOnlyList<NativeCompanionRecipientSelection>? Selections = null,
    IReadOnlyDictionary<string, NativeCompanionNewEntitlementBalances>? NewBalances = null,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>>? IncreasedHitDice = null,
    IReadOnlyDictionary<string, NativeCompanionEntitlementLoss>? Losses = null,
    NativeCreatureSynchronizedBindingChange? BindingChange = null);

// A pure removal of already earned occurrences, not a new acquisition or a
// generic retraining rule. The source owner must authorize the actual loss
// and each explicit relationship disposition. Remaining access is peer-based.
public sealed record NativeCompanionAcquisitionLoss(
    IReadOnlyList<string> ReleaseRelationshipIds,
    IReadOnlyDictionary<string, NativeCompanionEntitlementLoss> IndividualLosses);

// Explicit learning/improvement through the ordinary individual's existing
// training inputs. The source owner verifies the actual procedure and cost.
public sealed record NativeCompanionTrainingReceivingRequest(string RulesetId, string Fingerprint,
    string EventId, long ExpectedCharacterRevision, long ExpectedRelationshipRevision,
    NativeCompanionIndividualRevision Individual, NativeRecipientGrantIdentity Grant,
    IReadOnlyList<NativeCompanionIndividualRevision>? OtherIndividualRevisions = null,
    IReadOnlyList<NativeCompanionRecipientSelection>? Selections = null);

public sealed record NativeCompanionTrainingMaterialization(NativeEffectiveCreatureRequest Projection,
    NativeRecipientGrantIdentity Grant, string OccurrenceKey);

// Timing belongs to the existing effect owner. LiveOccurrence is its
// exact restored occurrence when expiring, not a companion-owned timer.
public sealed record NativeCompanionStatisticTimingEvidence(string OwnerId, long Revision,
    NativeEffectTimingOccurrence? LiveOccurrence = null);
public enum NativeCompanionStatisticOperation { Permanent, Activate, Expire }
public sealed record NativeCompanionStatisticReceivingRequest(string RulesetId, string Fingerprint,
    string EventId, long ExpectedCharacterRevision, long ExpectedRelationshipRevision,
    NativeCompanionIndividualRevision Individual, NativeCompanionStatisticOperation Operation,
    NativeRecipientGrantIdentity? Grant = null, NativeEffectTimingOccurrence? Establishment = null,
    NativeEffectTimingObservation? Observation = null, long? ExpectedEffectRevision = null,
    NativeCompanionNewEntitlementBalances? NewBalances = null, NativeCompanionEntitlementLoss? Loss = null,
    IReadOnlyList<NativeCompanionIndividualRevision>? OtherIndividualRevisions = null,
    IReadOnlyList<NativeCompanionRecipientSelection>? Selections = null);

public sealed record NativeCompanionStatisticMaterialization(NativeEffectiveCreatureRequest Projection,
    string OccurrenceKey, NativeCompanionStatisticOperation Operation,
    NativeEffectTimingOccurrence? Timing = null, NativeEffectTimingResult? Observation = null);

public sealed record NativeCompanionAttachmentReceivingRequest(string RulesetId, string Fingerprint,
    long ExpectedCharacterRevision, NativeCompanionIndividualRevision Individual,
    NativeCompanionInvocationAttachmentCommand Command, NativeCompanionNewEntitlementBalances? NewBalances = null,
    IReadOnlyList<NativeCompanionIndividualRevision>? OtherIndividualRevisions = null,
    IReadOnlyList<NativeCompanionRecipientSelection>? Selections = null);

public sealed record NativeCompanionLifecycleReceivingPlan(string Status,
    NativeCompanionRelationshipState? Relationships = null,
    NativeEffectiveCreatureProjection? EffectiveCreature = null,
    NativeRecipientGrantResolution? Grants = null,
    NativeHealthResult? Recovery = null,
    string? PreviousCreatureOccurrenceId = null,
    IReadOnlyList<string>? NewReceiptIds = null,
    IReadOnlyList<NativeCombatExecutionRevision>? Revisions = null, string? Reason = null,
    NativeHealthState? EntitlementHealth = null, IReadOnlyList<NativeResource>? EntitlementResources = null,
    IReadOnlyList<NativeCompanionIndividualEntitlementChange>? OtherEntitlements = null,
    NativeCompanionIndividualEntitlementChange? DepartingEntitlements = null,
    NativeCombatHealthExecutionPlan? ComposedRecovery = null,
    NativeCompanionTrainingMaterialization? Training = null,
    NativeCompanionStatisticMaterialization? Statistic = null,
    IReadOnlyList<NativeCreatureAdvancementEvidence>? NextAdvancements = null,
    NativeCompanionCreatedIndividual? CreatedIndividual = null);

/// <summary>The unused scope is a nonexistence dependency, not a prior
/// revision. Individual is the final candidate after relationship grants.</summary>
public sealed record NativeCompanionCreatedIndividual(NativeCreatureFoundationScope UnusedScope,
    NativeCompanionIndividualEvidence Individual);

public sealed record NativeCompanionIndividualEntitlementChange(NativeEffectiveCreatureProjection EffectiveCreature,
    NativeHealthState? Health, IReadOnlyList<NativeResource>? Resources);

public interface INativeCompanionLifecycleReceivingAuthority : INativeCompanionLifecycleAuthority, INativeHealthAuthority
{
    // Verify actual owner, complete current acquisitions/roster, individual
    // identities, independent saved HP/HD/resource/condition/equipment state,
    // actual source-specific lifecycle terms and costs, and fresh receipts.
    // Any supplied new pool/resource balance requires explicit source evidence;
    // new entitlements are not implicit healing or recovery. Verify the exact
    // authorized loss dispositions and old/new entitlements for the departing
    // individual; no implicit clamping or transfer to a replacement. Verify
    // each explicitly retained source remains applicable after departure;
    // removed sources, parked balances and earned choices must be recorded
    // in actual application history, not reissued as fresh entitlements.
    // Replacement must load an independent individual, not cloned old state.
    bool AuthorizesLifecycle(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionLifecycleReceivingRequest request);
    bool CanClaimReceipts(NativeCompanionLifecycleReceivingState state, IReadOnlyList<string> ids);
    // Existing owners receive the relationship, actual procedure effects and
    // source costs (including manifestation/position/encounter mapping where
    // required), the optional health candidate and all receipt claims together.
    // When CreatedIndividual is present, state contains the staged incoming
    // candidate, not a saved occurrence; atomically verify unused identity
    // and establish the final individual with the relationship and both receipts.
    // Refuse when any required owner cannot receive; this predicate writes nothing.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionLifecycleReceivingRequest request, NativeCompanionLifecycleReceivingPlan candidate);

    // The same owner verifies the prior applied receipt set, the newly
    // committed class history, exact individual state and any initial values.
    // A legacy lifecycle authority does not implicitly authorize advancement.
    bool AuthorizesAdvancement(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionAdvancementReceivingRequest request) => false;
    bool CanReceiveAdvancementAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionAdvancementReceivingRequest request, NativeCompanionLifecycleReceivingPlan candidate) => false;

    // Loss authorization is separate from ordinary advancement. Verify the
    // actual removed/expired sources, explicit release disposition, personal
    // effects, dependent permissions, and exact individual balance changes.
    bool AuthorizesAcquisitionLoss(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionAdvancementReceivingRequest request, NativeCompanionAcquisitionLoss loss) => false;
    bool CanReceiveAcquisitionLossAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionAdvancementReceivingRequest request, NativeCompanionAcquisitionLoss loss,
        NativeCompanionLifecycleReceivingPlan candidate) => false;

    // A separate, explicitly authorized binding/disposition operation for
    // an already-earned source. Verify actual application history (including
    // prior use/removal), retention terms, exact target, costs and receipt;
    // a removed binding may not be reissued as a fresh full balance.
    bool AuthorizesAdvancementBinding(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionAdvancementBindingRequest request) => false;
    bool CanReceiveAdvancementBindingAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionAdvancementBindingRequest request, NativeCompanionLifecycleReceivingPlan candidate) => false;

    // Existing individual/acquisition and external progression owners
    // verify exact previously applied and authoritative current milestones,
    // costs, all actual source/subject revisions and complete roster state.
    // The final gate rechecks every dependency and receives all changes.
    bool AuthorizesSynchronization(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionSynchronizationReceivingRequest request, IReadOnlyList<NativeCreatureSynchronizationDependency> prior,
        IReadOnlyList<NativeCreatureSynchronizationDependency> current) => false;
    bool CanReceiveSynchronizationAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionSynchronizationReceivingRequest request, NativeCompanionLifecycleReceivingPlan candidate) => false;

    // Existing acquisition owner verifies opportunity history, eligibility and cost.
    bool AuthorizesElective(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionElectiveReceivingRequest request) => false;
    bool CanReceiveElectiveAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionElectiveReceivingRequest request, NativeCompanionLifecycleReceivingPlan candidate) => false;

    // The existing individual/training and invoking source owners verify
    // learning requirements, costs, provenance, repeatability and prior
    // receipts. An acquired declaration alone is not authority to learn.
    bool AuthorizesTraining(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionTrainingReceivingRequest request) => false;
    bool CanReceiveTrainingAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionTrainingReceivingRequest request, NativeCompanionLifecycleReceivingPlan candidate) => false;
}

public interface INativeCompanionStatisticReceivingAuthority : INativeCompanionLifecycleReceivingAuthority,
    INativeEffectTimingAuthority
{
    // Verify the exact invoking procedure, durable learning/improvement or
    // proposed/actual timed occurrence, current effect-owner revision and
    // payload, cost, receipt, source history and balance dispositions.
    // Expiry may occur after the original relationship or source is lost.
    bool AuthorizesStatistic(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionStatisticReceivingRequest request);
    bool CanReceiveStatisticAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionStatisticReceivingRequest request, NativeCompanionLifecycleReceivingPlan candidate);
}

public interface INativeCompanionAttachmentReceivingAuthority : INativeCompanionLifecycleReceivingAuthority,
    INativeCompanionInvocationAttachmentAuthority
{
    // Existing owner verifies actual history, source-specific attachment
    // costs and exact new entitlement balances. No primary-source switch.
    bool AuthorizesAttachment(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionAttachmentReceivingRequest request);
    bool CanReceiveAttachmentAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionAttachmentReceivingRequest request, NativeCompanionLifecycleReceivingPlan candidate);
}

// Existing service selects the operation and loads its exact typed evidence.
// This is an in-process invocation contract, not an HTTP request DTO.
public enum NativeCompanionOwnerOperation { Lifecycle, Attachment, Advancement, AcquisitionLoss, Training, Statistic, AdvancementBinding, Elective, EstablishmentLifecycle, Synchronization, Transformation }

public sealed record NativeCompanionOwnerScope(Guid OwnerId, Guid CharacterId,
    string RulesetId, string Fingerprint, long CharacterRevision, long RelationshipRevision,
    NativeCompanionIndividualRevision Individual, string EventId, NativeCompanionOwnerOperation Operation);

public sealed record NativeCompanionOwnerEvidence(NativeCompanionOwnerScope Scope,
    NativeCompanionLifecycleReceivingState State,
    NativeCompanionLifecycleReceivingRequest? Lifecycle = null,
    NativeCompanionAttachmentReceivingRequest? Attachment = null,
    NativeCompanionAdvancementReceivingRequest? Advancement = null,
    NativeCompanionAcquisitionLoss? Loss = null,
    NativeCompanionTrainingReceivingRequest? Training = null,
    NativeCompanionStatisticReceivingRequest? Statistic = null,
    NativeCompanionAdvancementBindingRequest? AdvancementBinding = null,
    NativeCompanionElectiveReceivingRequest? Elective = null,
    NativeCompanionSynchronizationReceivingRequest? Synchronization = null,
    NativeCompanionTransformationReceivingRequest? Transformation = null);

/// <summary>Existing owning service independently authenticates the actor,
/// restores current and prior acquired scopes, full roster/individual state,
/// operation terms, and receipt history. Load returns null on any unresolved
/// owner dependency. The existing operation-specific authority and final
/// receiving predicates still apply. This interface is not registered in
/// Host DI or deserialized from a request; no permissive implementation.</summary>
public interface INativeCompanionOwnerReceivingAuthority : INativeCompanionLifecycleReceivingAuthority
{
    NativeCompanionOwnerEvidence? Load(NativeCompanionOwnerScope scope);
}

/// <summary>The existing establishment and roster owners jointly receive the same
/// individual transformation, its costs, receipt and all read revisions.
/// No separate establishment candidate may commit independently.</summary>
public interface INativeCompanionTransformationReceivingAuthority : INativeCompanionOwnerReceivingAuthority,
    INativeCreatureEstablishmentAuthority
{
    bool CanReceiveTransformationAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionTransformationReceivingRequest request, NativeCreatureEstablishmentEvidence establishment,
        NativeCompanionLifecycleReceivingPlan candidate);
}

/// <summary>Lifecycle receiving over canonical earned acquisitions and
/// complete independent individual snapshots. No replacement health reset,
/// arbitrary healing, revival, or source-specific manifestation policy.</summary>
public static class NativeCompanionLifecycleReceiving
{
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;
    private static NativeCompanionLifecycleReceivingPlan Fail(string status, string reason) => new(status, Reason: reason);

    /// <summary>Production-callable in-process receiving boundary. Only a
    /// scope/operation selector crosses this entry point; the existing
    /// owner loads exact state and operation evidence. All existing planners
    /// and their authority/atomic-receiving gates remain unchanged. Returned
    /// candidates are detached; the owner rechecks revisions and commits them
    /// and all receipts/effects through its existing transaction.</summary>
    public static NativeCompanionLifecycleReceivingPlan PlanOwnerLoaded(NativeCatalogSnapshot catalog,
        NativeCompanionOwnerScope scope, INativeCompanionOwnerReceivingAuthority authority)
    {
        if (scope is null || authority is null || scope.OwnerId == Guid.Empty || scope.CharacterId == Guid.Empty ||
            scope.RulesetId != catalog.RulesetId || scope.Fingerprint != catalog.Fingerprint ||
            scope.CharacterRevision < 0 || scope.RelationshipRevision < 0 || scope.Individual is null ||
            !Id(scope.EventId) || !Enum.IsDefined(scope.Operation))
            return Fail("invalid-input", "Exact owner, catalog, revision and operation selector required.");
        if (scope.Operation == NativeCompanionOwnerOperation.EstablishmentLifecycle)
            return authority is INativeCompanionEstablishmentLifecycleAuthority compound
                ? NativeCompanionEstablishmentLifecycle.Plan(catalog, scope, compound)
                : Fail("receiver-required", "Existing establishment and lifecycle owners must participate.");
        if (authority.Load(scope) is not { State: { } state } e || e.Scope != scope ||
            state.CharacterId != scope.CharacterId ||
            state.Relationships is null || state.Relationships.CharacterId != scope.CharacterId.ToString("D") ||
            state.Individual is null || state.Individual.Projection.OccurrenceId != scope.Individual.OccurrenceId)
            return Fail("unauthorized", "Actual current owner-loaded individual and relationship evidence required.");
        if (state.CharacterRevision != scope.CharacterRevision || state.Relationships.Revision != scope.RelationshipRevision ||
            !Matches(state.Individual, scope.Individual))
            return Fail("stale-revision", "Current owner-loaded character, individual or relationship revision changed.");

        var individuals = (state.OtherIndividuals ?? []).Append(state.Individual)
            .Concat(state.Replacement is { } replacement ? [replacement] : Array.Empty<NativeCompanionIndividualEvidence>())
            .ToArray();
        if (individuals.Any(i => i is null || i.Projection is null || i.Health is null || i.Resources is null) ||
            !NativeCreatureAdvancementBinding.ValidateIndividuals(scope.OwnerId,
                individuals.Select(i => (i.Projection, i.StateRevision, i.Advancement))))
            return Fail("unresolved-advancement-evidence", "Exact current individual advancement evidence required.");
        // Operation-specific planners verify the exact current basis and
        // retain bindings on individual-only materialization. A source change
        // requires explicit prior/next advancement receiving, never omission.
        if (e.Advancement?.NextAdvancements is { } proposed &&
            proposed.Any(a => a is null || a.Scope is null || a.Scope.OwnerId != scope.OwnerId))
            return Fail("unresolved-advancement-evidence", "Proposed advancement must belong to the same existing owner.");

        if (e.Synchronization?.NextAdvancements is { } synchronized &&
            synchronized.Any(a => a is null || a.Scope is null || a.Scope.OwnerId != scope.OwnerId))
            return Fail("unresolved-advancement-evidence", "Proposed synchronization must belong to the same existing owner.");
        int count = new object?[] { e.Lifecycle, e.Attachment, e.Advancement, e.Training, e.Statistic,
            e.AdvancementBinding, e.Elective, e.Synchronization, e.Transformation }.Count(x => x is not null);
        if (count != 1 || (scope.Operation == NativeCompanionOwnerOperation.AcquisitionLoss) != (e.Loss is not null))
            return Fail("invalid-input", "Exactly one owner-loaded operation required.");
        bool Exact(string ruleset, string fingerprint, string eventId, long characterRevision,
            long relationshipRevision, NativeCompanionIndividualRevision individual) =>
            ruleset == scope.RulesetId && fingerprint == scope.Fingerprint && eventId == scope.EventId &&
            characterRevision == scope.CharacterRevision && relationshipRevision == scope.RelationshipRevision &&
            individual == scope.Individual;

        return scope.Operation switch
        {
            NativeCompanionOwnerOperation.Lifecycle when e.Lifecycle is { Command: { } cmd } lifecycle &&
                cmd.CharacterId == state.Relationships.CharacterId &&
                Exact(lifecycle.RulesetId, lifecycle.Fingerprint, cmd.EventId, lifecycle.ExpectedCharacterRevision,
                    cmd.ExpectedRevision, lifecycle.Individual) => Plan(catalog, state, lifecycle, authority),
            NativeCompanionOwnerOperation.Attachment when e.Attachment is { Command: { } attach } attachment &&
                attach.CharacterId == state.Relationships.CharacterId &&
                Exact(attachment.RulesetId, attachment.Fingerprint, attach.EventId, attachment.ExpectedCharacterRevision,
                    attach.ExpectedRevision, attachment.Individual) &&
                authority is INativeCompanionAttachmentReceivingAuthority extension =>
                    PlanAttachment(catalog, state, attachment, extension),
            NativeCompanionOwnerOperation.Advancement when e.Advancement is { } advance &&
                Exact(advance.RulesetId, advance.Fingerprint, advance.EventId, advance.ExpectedCharacterRevision,
                    advance.ExpectedRelationshipRevision, advance.Individual) =>
                    PlanAdvancement(catalog, state, advance, authority),
            NativeCompanionOwnerOperation.AcquisitionLoss when e.Advancement is { } removal && e.Loss is { } loss &&
                Exact(removal.RulesetId, removal.Fingerprint, removal.EventId, removal.ExpectedCharacterRevision,
                    removal.ExpectedRelationshipRevision, removal.Individual) =>
                    PlanAcquisitionLoss(catalog, state, removal, loss, authority),
            NativeCompanionOwnerOperation.Training when e.Training is { } training &&
                Exact(training.RulesetId, training.Fingerprint, training.EventId, training.ExpectedCharacterRevision,
                    training.ExpectedRelationshipRevision, training.Individual) =>
                    PlanTraining(catalog, state, training, authority),
            NativeCompanionOwnerOperation.Statistic when e.Statistic is { } statistic &&
                Exact(statistic.RulesetId, statistic.Fingerprint, statistic.EventId, statistic.ExpectedCharacterRevision,
                    statistic.ExpectedRelationshipRevision, statistic.Individual) &&
                authority is INativeCompanionStatisticReceivingAuthority effect =>
                    PlanStatistic(catalog, state, statistic, effect),
            NativeCompanionOwnerOperation.AdvancementBinding when e.AdvancementBinding is { } binding &&
                Exact(binding.RulesetId, binding.Fingerprint, binding.EventId, binding.ExpectedCharacterRevision,
                    binding.ExpectedRelationshipRevision, binding.Individual) =>
                    PlanAdvancementBinding(catalog, scope.OwnerId, state, binding, authority),
            NativeCompanionOwnerOperation.Elective when e.Elective is { Selection: { } selection } elective &&
                Exact(elective.RulesetId, elective.Fingerprint, selection.EventId, elective.ExpectedCharacterRevision,
                    elective.ExpectedRelationshipRevision, elective.Individual) =>
                    PlanElective(catalog, state, elective, authority),
            NativeCompanionOwnerOperation.Synchronization when e.Synchronization is { } sync &&
                Exact(sync.RulesetId, sync.Fingerprint, sync.EventId, sync.ExpectedCharacterRevision,
                    sync.ExpectedRelationshipRevision, sync.Individual) => PlanSynchronization(catalog, state, sync, authority),
            NativeCompanionOwnerOperation.Transformation when e.Transformation is { } transformation &&
                Exact(transformation.RulesetId, transformation.Fingerprint, transformation.EventId,
                    transformation.ExpectedCharacterRevision, transformation.ExpectedRelationshipRevision, transformation.Individual) &&
                authority is INativeCompanionTransformationReceivingAuthority transforming =>
                    PlanTransformation(catalog, scope, state, transformation, transforming),
            _ => Fail("receiver-required", "Exact operation evidence and existing operation-specific owner required.")
        };
    }

    private static bool Matches(NativeCompanionIndividualEvidence e, NativeCompanionIndividualRevision revision) =>
        Id(e.Projection.OccurrenceId) && e.Projection.OccurrenceId == revision.OccurrenceId &&
        e.Health.OwnerId == revision.OccurrenceId && e.StateRevision >= 0 &&
        e.StateRevision == revision.StateRevision && e.Health.Revision == revision.HealthRevision;

    internal static bool HasState(NativeCompanionIndividualEvidence e, NativeEffectiveCreatureProjection? p) =>
        NativeCreatureEntitlementSettlement.Matches(e.Projection, e.Health, e.Resources, p);

    private static bool RosterMatches(NativeCompanionLifecycleReceivingState state, string relationshipId,
        NativeCompanionIndividualRevision target, IReadOnlyList<NativeCompanionIndividualRevision>? revisions)
    {
        var others = state.OtherIndividuals ?? [];
        revisions ??= [];
        var required = state.Relationships.Maintained.Where(rel => rel.RelationshipId != relationshipId)
            .Select(rel => rel.CreatureOccurrenceId).ToHashSet(StringComparer.Ordinal);
        return others.Count == required.Count && revisions.Count == required.Count &&
            others.Select(e => e.Projection.OccurrenceId).ToHashSet(StringComparer.Ordinal).SetEquals(required) &&
            revisions.Select(e => e.OccurrenceId).ToHashSet(StringComparer.Ordinal).SetEquals(required) &&
            others.All(e => revisions.Any(rev => Matches(e, rev))) &&
            !required.Contains(target.OccurrenceId) &&
            (state.Replacement is null || !required.Contains(state.Replacement.Projection.OccurrenceId));
    }

    private static NativeCompanionRosterProjection BindRoster(NativeCatalogSnapshot catalog,
        NativeCompanionLifecycleReceivingState state, NativeCompanionRelationshipState roster,
        NativeCompanionIndividualEvidence target, long characterRevision,
        IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> acquisitions,
        IReadOnlyList<NativeCompanionRecipientSelection>? selections)
    {
        var individuals = (state.OtherIndividuals ?? []).Append(target).Where(e => roster.Maintained.Any(rel =>
            rel.CreatureOccurrenceId == e.Projection.OccurrenceId)).ToArray();
        if (!NativeCreatureAdvancementBinding.ValidateIndividuals(null,
                individuals.Select(i => (i.Projection, i.StateRevision, i.Advancement))))
            return new("unresolved-advancement-evidence");
        return NativeCompanionRecipientBinding.ProjectRoster(catalog, state.CharacterId, characterRevision, roster,
            individuals.Select(e => e.Projection).ToArray(), acquisitions, state.CapacityGrants, selections,
            individuals.Select(e => e.Advancement).OfType<NativeCreatureAdvancementEvidence>().ToArray());
    }

    private static NativeEffectiveCreatureProjection? CurrentBasis(NativeCatalogSnapshot catalog,
        NativeCompanionLifecycleReceivingState state, NativeCompanionIndividualEvidence individual,
        bool independentOnly = false)
    {
        if (individual.Advancement is not { } advancement)
            return NativeEffectiveCreature.Resolve(catalog, individual.Projection);
        if (!NativeCreatureAdvancementBinding.ValidateIndividuals(null,
            [(individual.Projection, individual.StateRevision, advancement)]) ||
            !NativeCreatureAdvancementBinding.ValidateRoster(catalog, state.CharacterId, state.CharacterRevision,
                state.Acquisitions, [individual.Projection], [advancement])) return null;
        var projected = NativeCreatureAdvancement.ProjectEvidence(catalog, advancement.Scope, advancement);
        return projected.Status == "partial" && projected.Sources is { } sources &&
            (!independentOnly || sources.All(s => s.Retirement is not null ||
                s.Authority == NativeCreatureAdvancementAuthorityKind.IndependentCreature))
            ? projected.Creature : null;
    }

    // A separately authorized individual change updates the evidence's
    // individual revision, not its milestone, authorizing acquisition,
    // source or establishment. No new binding or independent growth.
    private static NativeCompanionIndividualEvidence RebaseIndividual(NativeCatalogSnapshot catalog, NativeCompanionIndividualEvidence individual,
        NativeEffectiveCreatureRequest request)
    {
        var revision = individual.StateRevision + 1;
        var advancement = individual.Advancement;
        return individual with
        {
            Projection = request,
            StateRevision = revision,
            Advancement = advancement is null ? null : advancement with
            {
                Scope = advancement.Scope with { StateRevision = revision },
                Projection = request,
                Sources = advancement.Sources.Select(s =>
                    NativeCreatureAdvancement.Read(catalog, s.DefinitionId)?.Authority ==
                        NativeCreatureAdvancementAuthorityKind.IndependentCreature &&
                    s.Milestone is { } m && m.SubjectId == individual.Projection.OccurrenceId &&
                    m.Revision == individual.StateRevision
                    ? s with { Milestone = m with { Revision = revision } } : s).ToArray()
            }
        };
    }

    private static IReadOnlyList<NativeCreatureAdvancementEvidence>? ChangedAdvancements(
        params NativeCompanionIndividualEvidence[] individuals)
    {
        var changed = individuals.Select(i => i.Advancement).OfType<NativeCreatureAdvancementEvidence>().ToArray();
        return changed.Length == 0 ? null : Array.AsReadOnly(changed);
    }

    private static bool UnchangedIndividual(NativeCompanionIndividualEvidence individual,
        NativeCompanionRosterProjection before, NativeCompanionRosterProjection after)
    {
        var occurrence = individual.Projection.OccurrenceId;
        var prior = before.Creatures?.GetValueOrDefault(occurrence);
        var later = after.Creatures?.GetValueOrDefault(occurrence);
        return HasState(individual, prior) && HasState(individual, later) &&
            (prior!.SubmittedContributionOccurrenceKeys ?? []).ToHashSet(StringComparer.Ordinal)
                .SetEquals(later!.SubmittedContributionOccurrenceKeys ?? []) &&
            prior.Values.OrderBy(v => v.Key).SequenceEqual(later.Values.OrderBy(v => v.Key)) &&
            (prior.AdvancementAttackCapacity ?? []).ToHashSet().SetEquals(later.AdvancementAttackCapacity ?? []) &&
            (prior.ActivatedTraits ?? []).ToHashSet().SetEquals(later.ActivatedTraits ?? []) &&
            (prior.ActivatedTraitGrants ?? []).ToHashSet().SetEquals(later.ActivatedTraitGrants ?? []) &&
            (before.Grants?.Contributions.Where(g => g.RecipientOccurrenceId == occurrence)
                .Select(g => g.OccurrenceKey) ?? []).ToHashSet(StringComparer.Ordinal)
                .SetEquals(after.Grants?.Contributions.Where(g => g.RecipientOccurrenceId == occurrence)
                    .Select(g => g.OccurrenceKey) ?? []);
    }

    private static void AddIndividualRevisions(List<NativeCombatExecutionRevision> revisions,
        NativeCompanionIndividualEvidence individual, NativeHealthState? health = null,
        IReadOnlyList<NativeResource>? resources = null)
    {
        var id = individual.Projection.OccurrenceId;
        revisions.Add(new("creature-state", id, individual.StateRevision,
            resources is null ? individual.StateRevision : individual.StateRevision + 1));
        revisions.Add(new("health", id, individual.Health.Revision, health?.Revision ?? individual.Health.Revision));
    }

    private static NativeCreatureEntitlementTransition ReceiveEntitlements(NativeCompanionIndividualEvidence individual,
        NativeEffectiveCreatureProjection? effective, NativeCompanionNewEntitlementBalances? balances,
        NativeCompanionEntitlementLoss? loss = null, IReadOnlyDictionary<string, int>? increasedHitDice = null) =>
        NativeCreatureEntitlementSettlement.Receive(individual.Projection, individual.StateRevision,
            individual.Health, individual.Resources, effective, balances?.HitDice, balances?.Resources,
            loss?.Health, loss?.Resources, increasedHitDice);

    // Bounded materialization of existing typed skill and competency
    // occurrences only. Other permanent statistics and temporary effects
    // need their respective state/effect receivers, not a new grant store.
    internal static NativeCompanionLifecycleReceivingPlan PlanTraining(NativeCatalogSnapshot catalog,
        NativeCompanionLifecycleReceivingState state, NativeCompanionTrainingReceivingRequest r,
        INativeCompanionLifecycleReceivingAuthority authority)
    {
        if (r.RulesetId != catalog.RulesetId || r.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (state.CharacterRevision != r.ExpectedCharacterRevision ||
            state.Relationships.Revision != r.ExpectedRelationshipRevision ||
            !Matches(state.Individual, r.Individual) || state.Individual.StateRevision == long.MaxValue)
            return Fail("stale-revision", "Current character, relationship or individual state changed.");
        if (!Id(r.EventId) || state.Replacement is not null || state.CombatRecoveryState is not null ||
            state.CharacterId.ToString("D") != state.Relationships.CharacterId ||
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, state.CharacterId, state.CharacterRevision,
                state.Acquisitions) is not { } canonical)
            return Fail("invalid-acquisition-scope", "Exact owner-restored acquisition scope required.");
        var relationship = state.Relationships.Maintained.SingleOrDefault(rel => rel.CreatureOccurrenceId == r.Individual.OccurrenceId);
        if (relationship is null || !RosterMatches(state, relationship.RelationshipId, r.Individual, r.OtherIndividualRevisions))
            return Fail("incomplete-roster-evidence", "Training requires complete maintained roster and exact individual revisions.");
        var acquired = canonical.SelectMany(a => a.Grants).Where(g => g.Identity == r.Grant).ToArray();
        if (acquired.Length != 1 || acquired[0] is not { Recipient: "companion", Executor: null, ResourceProvider: null } grant ||
            grant.Persistence is not ("learned" or "creature-permanent") ||
            grant.EffectKind is not ("skill-modifier" or "skill-proficiency" or "competency-ranks"))
            return Fail("unsupported-training-grant", "Only an exact earned individual training occurrence can materialize here.");

        var before = BindRoster(catalog, state, state.Relationships, state.Individual, state.CharacterRevision,
            state.Acquisitions, r.Selections);
        if (before.Status != "partial" || before.Grants is null ||
            !HasState(state.Individual, before.Creatures?.GetValueOrDefault(r.Individual.OccurrenceId)))
            return Fail("unresolved-individual-state", "Actual saved state and recipient projection must be established.");
        if (before.Grants.Applicability.Count(a => a.Grant.Identity == r.Grant &&
            a.RecipientOccurrenceId == r.Individual.OccurrenceId && a.Status == "requires-state-owner") != 1)
            return Fail("ineligible", "Earned training grant is not applicable to this individual.");
        if (!authority.AuthorizesTraining(catalog, state, r))
            return Fail("unauthorized", "The existing owner did not verify the actual learning procedure and cost.");

        var contribution = new NativeApplicableRecipientGrant(grant.Recipient, r.Individual.OccurrenceId,
            grant.EffectKind, grant.EffectId, grant.Amount, null, null, [grant]);
        var input = state.Individual.Projection;
        var basis = CurrentBasis(catalog, state, state.Individual);
        if (basis is not { Status: "partial" })
            return Fail("unresolved-creature", "Independent individual basis unresolved.");
        if (basis.SubmittedContributionOccurrenceKeys?.Contains(contribution.OccurrenceKey, StringComparer.Ordinal) == true)
            return Fail("already-materialized", "This exact individual training benefit is already present.");
        var next = input with { ApplicableRecipientOccurrenceId = input.OccurrenceId };
        if (contribution.SkillModifier() is { } modifier)
            next = next with { SkillModifierGrants = (next.SkillModifierGrants ?? []).Append(modifier).ToArray() };
        else if (contribution.SkillProficiency() is { } proficiency)
            next = next with { SkillProficiencyGrants = (next.SkillProficiencyGrants ?? []).Append(proficiency).ToArray() };
        else if (contribution.CompetencyTraining() is { } training)
            next = next with { CompetencyGrants = (next.CompetencyGrants ?? []).Append(training).ToArray() };
        else return Fail("unsupported-training-grant", "No ordinary training occurrence available.");

        var changed = RebaseIndividual(catalog, state.Individual, next);
        var after = BindRoster(catalog, state, state.Relationships, changed, state.CharacterRevision,
            state.Acquisitions, r.Selections);
        var effective = after.Creatures?.GetValueOrDefault(r.Individual.OccurrenceId);
        var key = grant.EffectId + (grant.EffectKind == "competency-ranks" ? ".level" :
            grant.EffectKind == "skill-proficiency" ? ".proficient" : ".total");
        if (after.Status != "partial" || !HasState(changed, effective) ||
            effective!.Values.GetValueOrDefault(key)?.Status != "resolved" ||
            effective.SubmittedContributionOccurrenceKeys?.Contains(contribution.OccurrenceKey, StringComparer.Ordinal) != true)
            return Fail("unresolved-training", "The ordinary individual training composer did not resolve the grant.");
        if ((state.OtherIndividuals ?? []).Any(other => !UnchangedIndividual(other, before, after)))
            return Fail("other-recipient-transition-required", "Training must not transfer another individual's benefits.");
        if (!authority.CanClaimReceipts(state, [r.EventId]))
            return Fail("duplicate-event", "Training receipt already claimed.");
        var revisions = new List<NativeCombatExecutionRevision> {
            new("character", state.Relationships.CharacterId, state.CharacterRevision, state.CharacterRevision),
            new("companion-relationship", state.Relationships.CharacterId, state.Relationships.Revision, state.Relationships.Revision),
            new("creature-state", r.Individual.OccurrenceId, state.Individual.StateRevision, state.Individual.StateRevision + 1),
            new("health", r.Individual.OccurrenceId, state.Individual.Health.Revision, state.Individual.Health.Revision)
        };
        foreach (var other in state.OtherIndividuals ?? []) AddIndividualRevisions(revisions, other);
        if (!NativeCreatureSynchronization.AddReads(catalog, NativeCreatureSynchronization.RosterEvidence(state), revisions))
            return Fail("unresolved-advancement-evidence", "Consistent external progression read dependencies required.");
        var candidate = new NativeCompanionLifecycleReceivingPlan("ready-for-owner-commit", state.Relationships,
            effective, after.Grants, NewReceiptIds: [r.EventId], Revisions: revisions.AsReadOnly(),
            Training: new(next, r.Grant, contribution.OccurrenceKey), NextAdvancements: ChangedAdvancements(changed));
        return authority.CanReceiveTrainingAtomically(catalog, state, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Training, procedure costs and receipt require atomic receiving.");
    }

    // Materialize the already authored typed statistics through the shared
    // projection and entitlement receivers. No arbitrary statistic writes,
    // wall-time expiration, newly selected durations or implicit HP refill.
    internal static NativeCompanionLifecycleReceivingPlan PlanStatistic(NativeCatalogSnapshot catalog,
        NativeCompanionLifecycleReceivingState state, NativeCompanionStatisticReceivingRequest r,
        INativeCompanionStatisticReceivingAuthority authority)
    {
        if (r.RulesetId != catalog.RulesetId || r.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (state.CharacterRevision != r.ExpectedCharacterRevision ||
            state.Relationships.Revision != r.ExpectedRelationshipRevision ||
            !Matches(state.Individual, r.Individual) || state.Individual.StateRevision == long.MaxValue)
            return Fail("stale-revision", "Current character, relationship or individual state changed.");
        bool expire = r.Operation == NativeCompanionStatisticOperation.Expire;
        bool activate = r.Operation == NativeCompanionStatisticOperation.Activate;
        bool timed = expire || activate;
        if (!Id(r.EventId) || !Enum.IsDefined(r.Operation) || state.Replacement is not null ||
            state.CombatRecoveryState is not null || (state.StatisticTiming is not null) != timed ||
            r.ExpectedEffectRevision.HasValue != timed || (r.Observation is not null) != timed ||
            (r.Establishment is not null) != activate || (r.Grant is null) != expire ||
            state.CharacterId.ToString("D") != state.Relationships.CharacterId ||
            r.NewBalances is { } balances && (balances.HitDice is null || balances.Resources is null) ||
            r.Loss is { } loss && loss.Health is null && loss.Resources is null ||
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, state.CharacterId, state.CharacterRevision,
                state.Acquisitions) is not { } canonical)
            return Fail("invalid-input", "Exact owner scope and explicit statistic operation required.");
        var effectState = state.StatisticTiming;
        if (effectState is not null && (effectState.Revision != r.ExpectedEffectRevision ||
            effectState.Revision is < 0 or long.MaxValue))
            return Fail("stale-revision", "Current effect-owner state changed.");
        if (effectState is not null && (!Id(effectState.OwnerId) || (effectState.LiveOccurrence is not null) != expire))
            return Fail("invalid-input", "Exact restored effect occurrence or fresh establishment required.");

        var individual = state.Individual;
        var input = individual.Projection;
        var relationship = state.Relationships.Maintained.SingleOrDefault(rel => rel.CreatureOccurrenceId == r.Individual.OccurrenceId);
        if ((!expire && relationship is null) ||
            !RosterMatches(state, relationship?.RelationshipId ?? "", r.Individual, r.OtherIndividualRevisions))
            return Fail("incomplete-roster-evidence", "Exact individual and complete maintained roster required.");
        var before = BindRoster(catalog, state, state.Relationships, individual, state.CharacterRevision,
            state.Acquisitions, r.Selections);
        var basis = CurrentBasis(catalog, state, individual);
        var beforeCreature = relationship is null ? basis : before.Creatures?.GetValueOrDefault(input.OccurrenceId);
        if (before.Status != (state.Relationships.Maintained.Count == 0 ? "unbound" : "partial") ||
            before.Grants is null || !HasState(individual, beforeCreature) || basis is not { Status: "partial" })
            return Fail("unresolved-individual-state", "Actual saved state and recipient projection must be established.");

        NativeEffectTimingOccurrence? timing = expire ? effectState!.LiveOccurrence : r.Establishment;
        NativeEffectTimingResult? observed = null;
        string key;
        NativeRecipientGrantOccurrence? grant = null;
        NativeCreatureStatisticInputs? materialized = null;
        if (expire)
        {
            key = timing!.SourceOccurrenceId;
            if (!Id(key) || timing.TargetId != input.OccurrenceId ||
                (input.TemporaryOccurrences ?? []).Count(l => l.SourceOccurrenceKeys?.SequenceEqual([key]) == true) != 1 ||
                timing.ActivationEventId == r.EventId)
                return Fail("invalid-input", "Exact existing timed statistic contribution required.");
        }
        else
        {
            var acquired = canonical.SelectMany(a => a.Grants).Where(g => g.Identity == r.Grant).ToArray();
            if (acquired.Length != 1 || acquired[0] is not { Recipient: "companion", Executor: null,
                    ResourceProvider: null } actual ||
                (activate ? actual.Persistence != "temporary" : actual.Persistence != "creature-permanent") ||
                before.Grants.Applicability.Count(a => a.Grant.Identity == r.Grant &&
                    a.RecipientOccurrenceId == input.OccurrenceId && a.Status == "requires-state-owner") != 1)
                return Fail("ineligible", "Exact applicable earned statistic occurrence required.");
            grant = actual;
            var contribution = new NativeApplicableRecipientGrant(grant.Recipient, input.OccurrenceId,
                grant.EffectKind, grant.EffectId, grant.Amount, null, null, [grant], grant.Recovery,
                grant.DieFaces, grant.BaseHitPointGain, grant.CastingAbility, grant.CastingMethod);
            materialized = contribution.Statistics();
            if (materialized is null)
                return Fail("unsupported-statistic-grant", "Use the actual owner for nonstatistic grants.");
            key = contribution.OccurrenceKey;
            if (basis.SubmittedContributionOccurrenceKeys?.Contains(key, StringComparer.Ordinal) == true)
                return Fail("already-materialized", "This exact individual benefit already exists.");
            if (activate && (timing!.SourceOccurrenceId != key || timing.SourceId != grant.Identity.Acquisition.FeatureId ||
                timing.TargetId != input.OccurrenceId || timing.ActivationEventId != r.EventId ||
                timing.Id == r.EventId || timing.Criteria is not { Count: > 0 } ||
                r.Observation!.ElapsedWorldSeconds != timing.ActivatedAtSeconds))
                return Fail("invalid-input", "The effect owner must establish the exact authored timed contribution.");
        }
        if (!authority.AuthorizesStatistic(catalog, state, r))
            return Fail("unauthorized", "Actual source, effect and individual owner procedure not verified.");
        if (timed)
        {
            if (r.Observation!.EventId != r.EventId)
                return Fail("invalid-input", "Observation must bind the exact receiving receipt.");
            observed = NativeEffectTiming.Evaluate(timing!, r.Observation, authority);
            if (observed.Status != (expire ? "terminate" : "retain"))
                return Fail(observed.Status == "retain" ? "effect-not-expired" : observed.Status,
                    observed.Reason ?? "Exact verified timing disposition required.");
        }

        var next = r.Operation switch
        {
            NativeCompanionStatisticOperation.Permanent => input with {
                PermanentOccurrences = (input.PermanentOccurrences ?? []).Append(materialized!).ToArray() },
            NativeCompanionStatisticOperation.Activate => input with {
                TemporaryOccurrences = (input.TemporaryOccurrences ?? []).Append(materialized!).ToArray() },
            _ => input with { TemporaryOccurrences = (input.TemporaryOccurrences ?? []).Where(l =>
                l.SourceOccurrenceKeys?.SequenceEqual([key]) != true).ToArray() }
        };
        var changed = RebaseIndividual(catalog, individual, next);
        var after = BindRoster(catalog, state, state.Relationships, changed, state.CharacterRevision,
            state.Acquisitions, r.Selections);
        var effective = relationship is null ? CurrentBasis(catalog, state, changed) :
            after.Creatures?.GetValueOrDefault(input.OccurrenceId);
        if (after.Status != before.Status || effective is not { Status: "partial" })
            return Fail("unresolved-creature", "Updated individual and roster must project through the ordinary mechanics.");
        if (grant is not null)
        {
            var valueKey = grant.EffectKind switch
            {
                "ability-addition" or "ability-minimum" or "ability-derived" => "ability." + grant.EffectId + ".score",
                "movement-speed" => "movement." + grant.EffectId + ".base",
                "defense-contribution" => "ac.base",
                "maximum-hp-addition" => "hit-points.maximum",
                "hit-die-pool" => "hit-dice.maximum",
                _ => null
            };
            if (valueKey is not null && effective.Values.GetValueOrDefault(valueKey)?.Status != "resolved" ||
                effective.SubmittedContributionOccurrenceKeys?.Contains(key, StringComparer.Ordinal) != true)
                return Fail("unresolved-statistic", "The ordinary statistic composer did not resolve the benefit.");
        }
        if ((state.OtherIndividuals ?? []).Any(other => !UnchangedIndividual(other, before, after)))
            return Fail("other-recipient-transition-required", "Individual improvement must not transfer another creature's benefits.");
        var transition = ReceiveEntitlements(individual, effective, r.NewBalances, r.Loss);
        if (transition.Status != "resolved")
            return Fail(transition.Status, transition.Reason ?? "Individual entitlement change rejected.");
        if (!authority.CanClaimReceipts(state, [r.EventId]))
            return Fail("duplicate-event", "Individual statistic receipt already claimed.");
        var revisions = new List<NativeCombatExecutionRevision> {
            new("character", state.Relationships.CharacterId, state.CharacterRevision, state.CharacterRevision),
            new("companion-relationship", state.Relationships.CharacterId, state.Relationships.Revision, state.Relationships.Revision),
            new("creature-state", input.OccurrenceId, individual.StateRevision, individual.StateRevision + 1),
            new("health", input.OccurrenceId, individual.Health.Revision, transition.Health?.Revision ?? individual.Health.Revision)
        };
        if (effectState is not null)
            revisions.Add(new("timed-effects", effectState.OwnerId, effectState.Revision, effectState.Revision + 1));
        foreach (var other in state.OtherIndividuals ?? []) AddIndividualRevisions(revisions, other);
        if (!NativeCreatureSynchronization.AddReads(catalog, NativeCreatureSynchronization.RosterEvidence(state), revisions))
            return Fail("unresolved-advancement-evidence", "Consistent external progression read dependencies required.");
        var candidate = new NativeCompanionLifecycleReceivingPlan("ready-for-owner-commit", state.Relationships,
            effective, after.Grants, NewReceiptIds: [r.EventId], Revisions: revisions.AsReadOnly(),
            EntitlementHealth: transition.Health, EntitlementResources: transition.Resources,
            Statistic: new(next, key, r.Operation, timing, observed), NextAdvancements: ChangedAdvancements(changed));
        return authority.CanReceiveStatisticAtomically(catalog, state, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Individual, effect, costs, entitlements and receipt require atomic receiving.");
    }

    internal static NativeCompanionLifecycleReceivingPlan PlanAttachment(NativeCatalogSnapshot catalog,
        NativeCompanionLifecycleReceivingState state, NativeCompanionAttachmentReceivingRequest r,
        INativeCompanionAttachmentReceivingAuthority authority)
    {
        if (r.RulesetId != catalog.RulesetId || r.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (state.CharacterRevision != r.ExpectedCharacterRevision ||
            state.Relationships.Revision != r.Command.ExpectedRevision || !Matches(state.Individual, r.Individual))
            return Fail("stale-revision", "Current character, relationship or individual state changed.");
        if (!Id(r.Command.EventId) || state.CharacterId.ToString("D") != state.Relationships.CharacterId ||
            state.Replacement is not null || r.NewBalances is not null &&
                (r.NewBalances.HitDice is null || r.NewBalances.Resources is null) ||
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, state.CharacterId, state.CharacterRevision,
                state.Acquisitions) is not { } canonical)
            return Fail("invalid-acquisition-scope", "Exact owner-restored acquisition scope required.");
        if (!state.Relationships.Maintained.Any(rel => rel.RelationshipId == r.Command.RelationshipId &&
                rel.CreatureOccurrenceId == r.Individual.OccurrenceId) ||
            !RosterMatches(state, r.Command.RelationshipId, r.Individual, r.OtherIndividualRevisions))
            return Fail("incomplete-roster-evidence", "Attachment requires complete maintained roster and exact individual revisions.");
        if (!authority.AuthorizesAttachment(catalog, state, r))
            return Fail("unauthorized", "Existing owner did not verify attachment and source-specific costs.");
        NativeCompanionRosterProjection Bind(NativeCompanionRelationshipState roster) =>
            BindRoster(catalog, state, roster, state.Individual, state.CharacterRevision, state.Acquisitions, r.Selections);
        var before = Bind(state.Relationships);
        if (before.Status != "partial" ||
            !HasState(state.Individual, before.Creatures?.GetValueOrDefault(r.Individual.OccurrenceId)))
            return Fail("unresolved-individual-state", "Actual saved state must match existing entitlements.");
        var basis = CurrentBasis(catalog, state, state.Individual);
        if (basis is not { Status: "partial" })
            return Fail("unresolved-creature", "Current individual advancement basis unresolved.");
        var attachment = NativeCompanionInvocationAttachment.Plan(state.Relationships, r.Command,
            NativeCompanionRecipientBinding.Facts(basis), NativeCompanionRecipientBinding.Entitlements(state.CharacterId, canonical),
            state.CapacityGrants, authority);
        if (attachment.Status != "resolved" || attachment.State is null)
            return Fail(attachment.Status, attachment.Reason ?? "Invocation attachment rejected.");
        var after = Bind(attachment.State);
        if (after.Status != "partial") return Fail(after.Status, "New recipient binding unresolved.");
        if ((state.OtherIndividuals ?? []).Any(other => !UnchangedIndividual(other, before, after)))
            return Fail("other-recipient-transition-required", "Attachment must not transfer another individual's benefits.");
        var effective = after.Creatures?.GetValueOrDefault(r.Individual.OccurrenceId);
        var transition = ReceiveEntitlements(state.Individual, effective, r.NewBalances);
        if (transition.Status != "resolved") return Fail(transition.Status, transition.Reason ?? "Entitlement change rejected.");
        if (!authority.CanClaimReceipts(state, [r.Command.EventId]))
            return Fail("duplicate-event", "Attachment receipt already claimed.");
        var revisions = new List<NativeCombatExecutionRevision> {
            new("character", state.Relationships.CharacterId, state.CharacterRevision, state.CharacterRevision),
            new("companion-relationship", state.Relationships.CharacterId, state.Relationships.Revision, attachment.State.Revision)
        };
        AddIndividualRevisions(revisions, state.Individual, transition.Health, transition.Resources);
        foreach (var other in state.OtherIndividuals ?? []) AddIndividualRevisions(revisions, other);
        if (!NativeCreatureSynchronization.AddReads(catalog, NativeCreatureSynchronization.RosterEvidence(state), revisions))
            return Fail("unresolved-advancement-evidence", "Consistent external progression read dependencies required.");
        var candidate = new NativeCompanionLifecycleReceivingPlan("ready-for-owner-commit", attachment.State,
            effective, after.Grants, NewReceiptIds: [r.Command.EventId], Revisions: revisions.AsReadOnly(),
            EntitlementHealth: transition.Health, EntitlementResources: transition.Resources,
            NextAdvancements: transition.Resources is not null && state.Individual.Advancement is not null
                ? ChangedAdvancements(RebaseIndividual(catalog, state.Individual, state.Individual.Projection)) : null);
        return authority.CanReceiveAttachmentAtomically(catalog, state, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Attachment, entitlement changes and receipt require atomic receiving.");
    }

    private static NativeCompanionLifecycleReceivingPlan PlanElective(NativeCatalogSnapshot catalog,
        NativeCompanionLifecycleReceivingState state, NativeCompanionElectiveReceivingRequest r,
        INativeCompanionLifecycleReceivingAuthority authority)
    {
        var individual = state.Individual;
        if (individual.Advancement is not { } current || individual.StateRevision is < 0 or >= long.MaxValue - 1 ||
            state.Replacement is not null || state.CombatRecoveryState is not null)
            return Fail("unresolved-elective-history", "Current established advancement and exact individual state required.");
        var relationship = state.Relationships.Maintained.SingleOrDefault(rel =>
            rel.CreatureOccurrenceId == individual.Projection.OccurrenceId);
        if (relationship is null || !RosterMatches(state, relationship.RelationshipId, r.Individual, r.OtherIndividualRevisions))
            return Fail("incomplete-roster-evidence", "Exact maintained individual and full roster required.");
        var before = BindRoster(catalog, state, state.Relationships, individual,
            state.CharacterRevision, state.Acquisitions, r.Selections);
        if (before.Status != "partial" || !HasState(individual, before.Creatures?.GetValueOrDefault(current.Scope.OccurrenceId)) ||
            (state.OtherIndividuals ?? []).Any(other => !HasState(other,
                before.Creatures?.GetValueOrDefault(other.Projection.OccurrenceId))))
            return Fail("unresolved-individual-state", "Actual current full roster and entitlements required.");
        var next = NativeCreatureElectives.Stage(catalog, current, r.Selection,
            r.AcceptedEventIds, r.ConsumedOpportunityIds, out var status);
        if (next is null) return Fail(status, "Elective opportunity, prior choices or receipt unavailable.");
        if (!authority.AuthorizesElective(catalog, state, r))
            return Fail("unauthorized", "Existing acquisition owner did not verify opportunity and cost.");
        var changed = individual with { StateRevision = next.Scope.StateRevision, Advancement = next };
        var after = BindRoster(catalog, state, state.Relationships, changed,
            state.CharacterRevision, state.Acquisitions, r.Selections);
        var effective = after.Creatures?.GetValueOrDefault(current.Scope.OccurrenceId);
        if (after.Status != "partial" || effective is not { Status: "partial" })
            return Fail(after.Status == "partial" ? "unresolved-creature" : after.Status, "Proposed elective projection unresolved.");
        if ((state.OtherIndividuals ?? []).Any(other => !UnchangedIndividual(other, before, after)))
            return Fail("other-recipient-transition-required", "Elective acquisition cannot move another individual's benefits.");
        var transition = ReceiveEntitlements(individual, effective, r.NewBalances, r.Loss);
        if (transition.Status != "resolved")
            return Fail(transition.Status, transition.Reason ?? "Elective entitlement settlement rejected.");
        if (!authority.CanClaimReceipts(state, [r.Selection.EventId]))
            return Fail("duplicate-event", "Elective receipt already claimed.");
        var revisions = new List<NativeCombatExecutionRevision>
        {
            new("character", state.Relationships.CharacterId, state.CharacterRevision, state.CharacterRevision),
            new("companion-relationship", state.Relationships.CharacterId, state.Relationships.Revision, state.Relationships.Revision),
            new("creature-state", current.Scope.OccurrenceId, individual.StateRevision, next.Scope.StateRevision),
            new("health", current.Scope.OccurrenceId, individual.Health.Revision, transition.Health?.Revision ?? individual.Health.Revision)
        };
        foreach (var other in state.OtherIndividuals ?? []) AddIndividualRevisions(revisions, other);
        if (!NativeCreatureSynchronization.AddReads(catalog, NativeCreatureSynchronization.RosterEvidence(state), revisions))
            return Fail("unresolved-advancement-evidence", "Consistent external progression read dependencies required.");
        var candidate = new NativeCompanionLifecycleReceivingPlan("ready-for-owner-commit", state.Relationships,
            effective, after.Grants, NewReceiptIds: [r.Selection.EventId], Revisions: revisions.AsReadOnly(),
            EntitlementHealth: transition.Health, EntitlementResources: transition.Resources, NextAdvancements: [next]);
        return authority.CanReceiveElectiveAtomically(catalog, state, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Choice, costs, receipt and complete roster require atomic receiving.");
    }

    private static NativeCompanionLifecycleReceivingPlan PlanTransformation(NativeCatalogSnapshot catalog,
        NativeCompanionOwnerScope scope, NativeCompanionLifecycleReceivingState state,
        NativeCompanionTransformationReceivingRequest r, INativeCompanionTransformationReceivingAuthority authority)
    {
        var individual = state.Individual;
        var input = individual.Projection;
        var expected = new NativeCreatureFoundationScope(scope.OwnerId, catalog.RulesetId, catalog.Fingerprint,
            input.DefinitionId, input.OccurrenceId, individual.StateRevision);
        if (r.Transformation != new NativeCreatureEstablishmentScope(expected, r.EventId,
                NativeCreatureEstablishmentOperation.Transform, individual.Health.Revision) ||
            individual.StateRevision is < 0 or >= long.MaxValue - 1 ||
            state.Replacement is not null || state.CombatRecoveryState is not null)
            return Fail("invalid-input", "Exact existing individual and transformation scope required.");
        var relationship = state.Relationships.Maintained.SingleOrDefault(rel => rel.CreatureOccurrenceId == input.OccurrenceId);
        if (relationship is null || !RosterMatches(state, relationship.RelationshipId, r.Individual, r.OtherIndividualRevisions))
            return Fail("incomplete-roster-evidence", "Complete actual maintained roster required.");
        if (authority.Load(r.Transformation) is not { } evidence || evidence.Scope != r.Transformation ||
            evidence.Prior is not { } previous || previous.Scope != expected || previous.Projection != input ||
            (individual.Advancement is { } saved ? previous != saved :
                previous.Establishment != NativeCreatureFoundationEstablishment.Ordinary ||
                previous.Sources is not { Count: 0 } || previous.Characters is not { Count: 0 }) ||
            evidence.Health != individual.Health || evidence.Resources is null ||
            !evidence.Resources.ToHashSet().SetEquals(individual.Resources) ||
            evidence.Next is not { } next || next.Scope != expected with { StateRevision = individual.StateRevision + 1 } ||
            next.Projection != input)
            return Fail("stale-revision", "Exact actual and proposed same-individual establishment evidence required.");
        var before = BindRoster(catalog, state, state.Relationships, individual, state.CharacterRevision,
            state.Acquisitions, r.Selections);
        var prior = before.Creatures?.GetValueOrDefault(input.OccurrenceId);
        if (before.Status != "partial" || !HasState(individual, prior))
            return Fail("unresolved-individual-state", "Actual current roster entitlements required.");
        var changed = individual with { StateRevision = next.Scope.StateRevision, Advancement = next };
        var after = BindRoster(catalog, state, state.Relationships, changed, state.CharacterRevision,
            state.Acquisitions, r.Selections);
        var effective = after.Creatures?.GetValueOrDefault(input.OccurrenceId);
        if (after.Status != "partial" || effective is not { Status: "partial" })
            return Fail(after.Status == "partial" ? "unresolved-creature" : after.Status, "Proposed roster transformation unresolved.");
        if ((state.OtherIndividuals ?? []).Any(other => !UnchangedIndividual(other, before, after)) ||
            !(before.Grants?.Contributions.Select(g => (g.RecipientOccurrenceId, g.OccurrenceKey)) ?? [])
                .ToHashSet().SetEquals(after.Grants?.Contributions.Select(g => (g.RecipientOccurrenceId, g.OccurrenceKey)) ?? []))
            return Fail("other-recipient-transition-required", "Transformation cannot implicitly change recipient grant allocation.");
        var staged = NativeCreatureEstablishmentReceiving.StageTransformation(catalog, evidence, authority, prior!, effective);
        if (staged.Status != "ready-for-owner-commit" || staged.Individual != next || staged.Health is null ||
            staged.Resources is null || staged.Revisions is null || staged.RequiresUnusedOccurrence)
            return Fail(staged.Status, staged.Reason ?? "Same-individual transformation did not resolve.");
        if (!authority.CanClaimReceipts(state, [r.EventId]))
            return Fail("duplicate-event", "Transformation receipt already claimed.");
        var revisions = staged.Revisions.ToList();
        var characterId = state.Relationships.CharacterId;
        if (!revisions.Any(revision => revision.Domain == "character" && revision.OwnerId == characterId))
            revisions.Add(new("character", characterId, state.CharacterRevision, state.CharacterRevision));
        revisions.Add(new("companion-relationship", characterId, state.Relationships.Revision, state.Relationships.Revision));
        foreach (var other in state.OtherIndividuals ?? []) AddIndividualRevisions(revisions, other);
        if (!NativeCreatureSynchronization.AddReads(catalog, NativeCreatureSynchronization.RosterEvidence(state), revisions))
            return Fail("unresolved-advancement-evidence", "Consistent external progression dependencies required.");
        var candidate = new NativeCompanionLifecycleReceivingPlan("ready-for-owner-commit", state.Relationships,
            effective, after.Grants, NewReceiptIds: [r.EventId], Revisions: revisions.AsReadOnly(),
            EntitlementHealth: staged.Health == individual.Health ? null : staged.Health,
            EntitlementResources: staged.Resources.ToHashSet().SetEquals(individual.Resources) ? null : staged.Resources,
            NextAdvancements: [next]);
        return authority.CanReceiveTransformationAtomically(catalog, state, r, evidence, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Transformation, complete roster, costs and receipt require one existing transaction.");
    }

    private static NativeCompanionLifecycleReceivingPlan PlanAdvancementBinding(NativeCatalogSnapshot catalog,
        Guid ownerId, NativeCompanionLifecycleReceivingState state, NativeCompanionAdvancementBindingRequest r,
        INativeCompanionLifecycleReceivingAuthority authority)
    {
        var individual = state.Individual;
        var input = individual.Projection;
        if (!Id(r.EventId) || !Id(r.BindingOccurrenceId) || !Enum.IsDefined(r.Operation) ||
            individual.StateRevision is < 0 or >= long.MaxValue - 1 ||
            state.Replacement is not null || state.CombatRecoveryState is not null ||
            r.Character is not { } character || character.CharacterId != state.CharacterId ||
            character.CharacterRevision != state.CharacterRevision ||
            r.NewBalances is { } balances && (balances.HitDice is null || balances.Resources is null) ||
            (r.Source is not null) != (r.Operation == NativeCompanionAdvancementBindingOperation.Bind) ||
            r.RetainFoundationAndCapabilities && r.Operation != NativeCompanionAdvancementBindingOperation.Suspend ||
            r.ReconcileRetainedGrowth && r.Operation is not
                (NativeCompanionAdvancementBindingOperation.Restore or NativeCompanionAdvancementBindingOperation.Reestablish) ||
            r.Loss is { } loss && loss.Health is null && loss.Resources is null)
            return Fail("invalid-input", "Exact binding operation and current owner-restored character evidence required.");
        var relationship = state.Relationships.Maintained.SingleOrDefault(rel => rel.CreatureOccurrenceId == input.OccurrenceId);
        if (relationship is null || !RosterMatches(state, relationship.RelationshipId, r.Individual, r.OtherIndividualRevisions))
            return Fail("incomplete-roster-evidence", "Exact maintained individual and full roster required.");
        var before = BindRoster(catalog, state, state.Relationships, individual, state.CharacterRevision,
            state.Acquisitions, r.Selections);
        var prior = before.Creatures?.GetValueOrDefault(input.OccurrenceId);
        if (before.Status != "partial" || !HasState(individual, prior) ||
            (state.OtherIndividuals ?? []).Any(other => !HasState(other, before.Creatures?.GetValueOrDefault(other.Projection.OccurrenceId))))
            return Fail("unresolved-individual-state", "Actual current roster entitlements must match.");
        var priorEvidence = individual.Advancement;
        var sources = priorEvidence?.Sources ?? [];
        // A genuinely additive peer may bind to an already governed
        // individual. The canonical source test below excludes replacement
        // foundations and capability gates; no primary source is implied.
        var selected = sources.SingleOrDefault(s => s.OccurrenceId == r.BindingOccurrenceId);
        var target = r.Operation == NativeCompanionAdvancementBindingOperation.Bind ? r.Source : selected;
        if (target is null || target.OccurrenceId != r.BindingOccurrenceId ||
            target.CharacterId != state.CharacterId || target.CharacterAcquisition is null || target.Milestone is not null ||
            (target.Retirement is not null) != (r.Operation == NativeCompanionAdvancementBindingOperation.Reestablish) ||
            NativeCreatureAdvancement.Read(catalog, target.DefinitionId) is not { } definition ||
            !(r.RetainFoundationAndCapabilities ||
                r.Operation is (NativeCompanionAdvancementBindingOperation.Restore or NativeCompanionAdvancementBindingOperation.Reestablish) &&
                    target.Suspension?.RetainedMilestone is not null
                    ? NativeCreatureAdvancement.SupportsRetainedSuspension(definition)
                    : NativeCreatureAdvancement.SupportsAdditiveBinding(definition)) ||
            (r.Operation == NativeCompanionAdvancementBindingOperation.Bind && (selected is not null || target.Suspension is not null ||
                target.ElectiveReceipts is { Count: > 0 })) ||
            (r.Operation == NativeCompanionAdvancementBindingOperation.Suspend && target.Suspension is not null) ||
            (r.Operation is (NativeCompanionAdvancementBindingOperation.Restore or NativeCompanionAdvancementBindingOperation.Reestablish) &&
                target.Suspension is null) ||
            (r.Operation == NativeCompanionAdvancementBindingOperation.Reestablish &&
                target.Retirement!.LastCharacterRevision >= state.CharacterRevision))
            return Fail("unsupported-advancement-binding", "Exact character-derived source and explicit supported disposition required.");
        if (r.Operation == NativeCompanionAdvancementBindingOperation.Remove &&
            (target.Suspension is not null || target.ElectiveReceipts is { Count: > 0 }))
            return Fail("advancement-transition-required", "Permanent removal of retained balances or historical choices requires explicit historical disposition.");
        if (!authority.AuthorizesAdvancementBinding(catalog, state, r))
            return Fail("unauthorized", "Existing owner did not verify actual binding history, source applicability and costs.");
        int? retainedMilestone = null;
        if (r.RetainFoundationAndCapabilities)
        {
            if (priorEvidence is null || sources.Count(s => s.DefinitionId == target.DefinitionId) != 1)
                return Fail("unsupported-advancement-binding", "Retained source requires an unambiguous applied binding.");
            var applied = NativeCreatureAdvancement.ProjectEvidence(catalog, priorEvidence.Scope, priorEvidence);
            retainedMilestone = applied.Sources?.SingleOrDefault(s => s.OccurrenceId == target.OccurrenceId)?.AppliedMilestone;
            if (applied.Status != "partial" || retainedMilestone is not > 0)
                return Fail("unresolved-advancement-evidence", "Exact prior applied milestone required for retention.");
        }
        var nextRevision = individual.StateRevision + 1;
        var rebased = RebaseIndividual(catalog, individual, input);
        var nextSources = (rebased.Advancement?.Sources ?? []).ToList();
        int index = nextSources.FindIndex(s => s.OccurrenceId == r.BindingOccurrenceId);
        switch (r.Operation)
        {
            case NativeCompanionAdvancementBindingOperation.Bind:
                nextSources.Add(target); break;
            case NativeCompanionAdvancementBindingOperation.Remove:
                nextSources.RemoveAt(index); break;
            case NativeCompanionAdvancementBindingOperation.Suspend:
                nextSources[index] = target with { Suspension = new(r.EventId, [], [], retainedMilestone) }; break;
            case NativeCompanionAdvancementBindingOperation.Restore:
                nextSources[index] = target with { Suspension = null }; break;
            case NativeCompanionAdvancementBindingOperation.Reestablish:
                nextSources[index] = target with { Suspension = null, Retirement = null }; break;
        }
        var scope = new NativeCreatureFoundationScope(ownerId, catalog.RulesetId, catalog.Fingerprint,
            input.DefinitionId, input.OccurrenceId, nextRevision);
        var evidence = new NativeCreatureAdvancementEvidence(scope,
            priorEvidence?.Establishment ?? NativeCreatureFoundationEstablishment.Ordinary,
            input, nextSources.ToArray(), [character]);
        var changed = rebased with { Advancement = evidence };
        var after = BindRoster(catalog, state, state.Relationships, changed, state.CharacterRevision,
            state.Acquisitions, r.Selections);
        var effective = after.Creatures?.GetValueOrDefault(input.OccurrenceId);
        if (after.Status != "partial" || effective is not { Status: "partial" })
            return Fail(after.Status == "partial" ? "unresolved-creature" : after.Status, "Proposed advancement binding unresolved.");
        if ((state.OtherIndividuals ?? []).Any(other => !UnchangedIndividual(other, before, after)))
            return Fail("other-recipient-transition-required", "Binding must not move another individual's benefits.");
        // This operation suspends only removable additive benefits, never the size
        // or terms of a retained pool/resource. A separate owner rule is
        // required for partial suspension, resizing or type conversion.
        var removedDice = individual.Health.HitDice.Where(p =>
            !effective.HitDice.Any(e => e.OccurrenceId == p.Entitlement.OccurrenceId)).ToArray();
        var removedResources = individual.Resources.Where(p => !effective.Resources.Any(e => e.Id == p.Id)).ToArray();
        var addedDice = effective.HitDice.Where(e =>
            !individual.Health.HitDice.Any(p => p.Entitlement.OccurrenceId == e.OccurrenceId)).ToArray();
        var addedResources = effective.Resources.Where(e => !individual.Resources.Any(p => p.Id == e.Id)).ToArray();
        if (individual.Health.HitDice.Any(p => effective.HitDice.Any(e =>
                e.OccurrenceId == p.Entitlement.OccurrenceId && e != p.Entitlement)) ||
            individual.Resources.Any(p => effective.Resources.Any(e => e.Id == p.Id && e != p with { Current = null })) ||
            removedDice.Any(p => p.Entitlement.SourceId != target.DefinitionId) ||
            addedDice.Any(p => p.SourceId != target.DefinitionId) ||
            removedResources.Concat(addedResources).Any(p =>
                !NativeCreatureAdvancement.DeclaresResource(definition, p.Id)))
            return Fail("entitlement-transition-unresolved", "Partial or unrelated entitlement change requires its owning rule.");
        var restoring = r.Operation is NativeCompanionAdvancementBindingOperation.Restore or
            NativeCompanionAdvancementBindingOperation.Reestablish;
        var adding = r.Operation == NativeCompanionAdvancementBindingOperation.Bind || restoring;
        if (adding ? removedDice.Length != 0 || removedResources.Length != 0 || r.Loss is not null :
            addedDice.Length != 0 || addedResources.Length != 0 || r.NewBalances is not null)
            return Fail("entitlement-transition-unresolved", "Binding disposition must have the declared direction of entitlement change.");
        if (restoring)
        {
            var retained = target.Suspension!;
            var newDice = r.NewBalances?.HitDice ?? new Dictionary<string, int>();
            var newResources = r.NewBalances?.Resources ?? new Dictionary<string, int>();
            if (!NativeCreatureEntitlementSettlement.MatchesRetainedRestoration(retained, addedDice, addedResources,
                newDice, newResources, r.ReconcileRetainedGrowth))
                return Fail("retained-balance-required", "Restore exact retained balances and terms, or explicitly reconcile same-identity capacity growth.");
        }
        var transition = ReceiveEntitlements(individual, effective, r.NewBalances, r.Loss);
        if (transition.Status != "resolved")
            return Fail(transition.Status, transition.Reason ?? "Binding entitlement settlement rejected.");
        if (r.Operation == NativeCompanionAdvancementBindingOperation.Suspend)
        {
            // Capture actual unavailable balances, never a caller-selected
            // refill. Existing owner persists this exact candidate.
            nextSources[index] = target with { Suspension = new(r.EventId,
                Array.AsReadOnly(removedDice), Array.AsReadOnly(removedResources), retainedMilestone) };
            evidence = evidence with { Sources = nextSources.ToArray() };
            changed = changed with { Advancement = evidence };
            var checkedAfter = BindRoster(catalog, state, state.Relationships, changed, state.CharacterRevision,
                state.Acquisitions, r.Selections);
            if (checkedAfter.Status != "partial")
                return Fail(checkedAfter.Status, "Retained suspension balance coverage unresolved.");
        }
        if (!authority.CanClaimReceipts(state, [r.EventId]))
            return Fail("duplicate-event", "Advancement binding receipt already claimed.");
        var revisions = new List<NativeCombatExecutionRevision> {
            new("character", state.Relationships.CharacterId, state.CharacterRevision, state.CharacterRevision),
            new("companion-relationship", state.Relationships.CharacterId, state.Relationships.Revision, state.Relationships.Revision),
            new("creature-state", input.OccurrenceId, individual.StateRevision, nextRevision),
            new("health", input.OccurrenceId, individual.Health.Revision, transition.Health?.Revision ?? individual.Health.Revision)
        };
        foreach (var other in state.OtherIndividuals ?? []) AddIndividualRevisions(revisions, other);
        if (!NativeCreatureSynchronization.AddReads(catalog, NativeCreatureSynchronization.RosterEvidence(state), revisions))
            return Fail("unresolved-advancement-evidence", "Consistent external progression read dependencies required.");
        var candidate = new NativeCompanionLifecycleReceivingPlan("ready-for-owner-commit", state.Relationships,
            effective, after.Grants, NewReceiptIds: [r.EventId], Revisions: revisions.AsReadOnly(),
            EntitlementHealth: transition.Health, EntitlementResources: transition.Resources, NextAdvancements: [evidence]);
        return authority.CanReceiveAdvancementBindingAtomically(catalog, state, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Binding, retained balances, costs and receipt require atomic receiving.");
    }

    private static NativeCompanionLifecycleReceivingPlan PlanSynchronization(NativeCatalogSnapshot catalog,
        NativeCompanionLifecycleReceivingState state, NativeCompanionSynchronizationReceivingRequest r,
        INativeCompanionLifecycleReceivingAuthority authority)
    {
        var target = state.Relationships.Maintained.SingleOrDefault(rel => rel.CreatureOccurrenceId == r.Individual.OccurrenceId);
        if (state.Replacement is not null || state.CombatRecoveryState is not null || target is null ||
            !RosterMatches(state, target.RelationshipId, r.Individual, r.OtherIndividualRevisions) ||
            r.NextAdvancements is not { Count: > 0 and <= 100 } proposed ||
            proposed.Any(e => e is null || e.Scope is null) ||
            proposed.Select(e => e.Scope.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != proposed.Count ||
            r.BindingChange is not null && (proposed.Count != 1 || proposed[0].Scope.OccurrenceId != r.Individual.OccurrenceId))
            return Fail("incomplete-roster-evidence", "Exact maintained roster and changed synchronization snapshots required.");
        var individuals = (state.OtherIndividuals ?? []).Append(state.Individual)
            .ToDictionary(i => i.Projection.OccurrenceId, StringComparer.Ordinal);
        var next = new Dictionary<string, NativeCompanionIndividualEvidence>(individuals, StringComparer.Ordinal);
        foreach (var evidence in proposed)
        {
            var id = evidence.Scope.OccurrenceId;
            if (!individuals.TryGetValue(id, out var individual) || individual.Advancement is not { } prior ||
                individual.StateRevision is < 0 or >= long.MaxValue - 1 ||
                evidence.Scope != prior.Scope with { StateRevision = individual.StateRevision + 1 } ||
                evidence.Projection != individual.Projection || evidence.Establishment != prior.Establishment ||
                !(r.BindingChange is { } binding
                    ? NativeCreatureSynchronization.TryBindingTransition(catalog, prior, evidence, binding)
                    : NativeCreatureSynchronization.TryTransition(catalog, prior, evidence, out bool advanced) && advanced))
                return Fail("synchronization-transition-unresolved", "Exact retained progression or explicit additive binding change required.");
            next[id] = individual with { StateRevision = evidence.Scope.StateRevision, Advancement = evidence };
        }
        var changedIds = proposed.Select(e => e.Scope.OccurrenceId).ToHashSet(StringComparer.Ordinal);
        if (r.NewBalances is { } newBalances && newBalances.Any(p => !changedIds.Contains(p.Key) ||
                p.Value is null || p.Value.HitDice is null || p.Value.Resources is null) ||
            r.IncreasedHitDice is { } increases && increases.Any(p => !changedIds.Contains(p.Key) ||
                p.Value is null || p.Value.Count == 0) ||
            r.Losses is { } losses && losses.Any(p => !changedIds.Contains(p.Key) ||
                p.Value is null || p.Value.Health is null && p.Value.Resources is null))
            return Fail("invalid-input", "Balance dispositions must belong to the actual changing individuals.");
        var nextState = state with
        {
            Individual = next[r.Individual.OccurrenceId],
            OtherIndividuals = (state.OtherIndividuals ?? []).Select(i => next[i.Projection.OccurrenceId]).ToArray()
        };
        var before = BindRoster(catalog, state, state.Relationships, state.Individual,
            state.CharacterRevision, state.Acquisitions, r.Selections);
        if (before.Status != "partial" || individuals.Values.Any(i =>
                !HasState(i, before.Creatures?.GetValueOrDefault(i.Projection.OccurrenceId))))
            return Fail("unresolved-individual-state", "Complete actual prior applied roster state required.");
        var after = BindRoster(catalog, nextState, state.Relationships, nextState.Individual,
            state.CharacterRevision, state.Acquisitions, r.Selections);
        var readEvidence = r.BindingChange is null ? NativeCreatureSynchronization.RosterEvidence(nextState) :
            NativeCreatureSynchronization.RosterEvidence(state).Concat(NativeCreatureSynchronization.RosterEvidence(nextState));
        if (after.Status != "partial" ||
            NativeCreatureSynchronization.Dependencies(catalog, NativeCreatureSynchronization.RosterEvidence(state)) is not { } priorDependencies ||
            NativeCreatureSynchronization.Dependencies(catalog, readEvidence) is not { } currentDependencies)
            return Fail("unresolved-advancement-evidence", "All individuals sharing a changed dependency must receive consistent current evidence.");
        if (!authority.AuthorizesSynchronization(catalog, state, r, priorDependencies, currentDependencies))
            return Fail("unauthorized", "Existing owners did not verify actual applied and authoritative current progression.");
        var revisions = new List<NativeCombatExecutionRevision>
        {
            new("character", state.Relationships.CharacterId, state.CharacterRevision, state.CharacterRevision),
            new("companion-relationship", state.Relationships.CharacterId, state.Relationships.Revision, state.Relationships.Revision)
        };
        var entitlements = new Dictionary<string, NativeCompanionIndividualEntitlementChange>(StringComparer.Ordinal);
        foreach (var (id, individual) in individuals)
        {
            var effective = after.Creatures?.GetValueOrDefault(id);
            if (effective is not { Status: "partial" })
                return Fail("unresolved-creature", "Every current individual projection required.");
            if (!changedIds.Contains(id) && !UnchangedIndividual(individual, before, after))
                return Fail("other-recipient-transition-required", "Synchronization cannot redistribute another individual's benefits.");
            var balances = r.NewBalances?.GetValueOrDefault(id);
            if (!NativeCreatureElectives.ReconcilesInactive(individual.Advancement, next[id].Advancement,
                individual.Health, individual.Resources, balances?.HitDice, balances?.Resources))
                return Fail("retained-balance-required", "Inactive elective balances must be exactly retained or restored.");
            var transition = ReceiveEntitlements(individual, effective, balances,
                r.Losses?.GetValueOrDefault(id), r.IncreasedHitDice?.GetValueOrDefault(id));
            if (transition.Status != "resolved")
                return Fail(transition.Status, transition.Reason ?? "Synchronized entitlement settlement rejected.");
            revisions.Add(new("creature-state", id, individual.StateRevision, next[id].StateRevision));
            revisions.Add(new("health", id, individual.Health.Revision, transition.Health?.Revision ?? individual.Health.Revision));
            entitlements[id] = new(effective, transition.Health, transition.Resources);
        }
        if (!NativeCreatureSynchronization.AddReads(catalog, readEvidence, revisions))
            return Fail("unresolved-advancement-evidence", "Consistent current external progression read dependencies required.");
        if (!authority.CanClaimReceipts(state, [r.EventId]))
            return Fail("duplicate-event", "Synchronization receipt already claimed.");
        var received = entitlements[r.Individual.OccurrenceId];
        var candidate = new NativeCompanionLifecycleReceivingPlan("ready-for-owner-commit", state.Relationships,
            received.EffectiveCreature, after.Grants, NewReceiptIds: [r.EventId], Revisions: revisions.AsReadOnly(),
            EntitlementHealth: received.Health, EntitlementResources: received.Resources,
            OtherEntitlements: (state.OtherIndividuals ?? []).Select(i => entitlements[i.Projection.OccurrenceId]).ToArray(),
            NextAdvancements: Array.AsReadOnly(proposed.ToArray()));
        return authority.CanReceiveSynchronizationAtomically(catalog, state, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Synchronized sources, roster, entitlements and receipt require atomic receiving.");
    }

    internal static NativeCompanionLifecycleReceivingPlan PlanAdvancement(NativeCatalogSnapshot catalog,
        NativeCompanionLifecycleReceivingState state, NativeCompanionAdvancementReceivingRequest r,
        INativeCompanionLifecycleReceivingAuthority authority) =>
        PlanAcquisitionChange(catalog, state, r, authority, null);

    internal static NativeCompanionLifecycleReceivingPlan PlanAcquisitionLoss(NativeCatalogSnapshot catalog,
        NativeCompanionLifecycleReceivingState state, NativeCompanionAdvancementReceivingRequest r,
        NativeCompanionAcquisitionLoss loss, INativeCompanionLifecycleReceivingAuthority authority) =>
        PlanAcquisitionChange(catalog, state, r, authority, loss);

    private static NativeCompanionLifecycleReceivingPlan PlanAcquisitionChange(NativeCatalogSnapshot catalog,
        NativeCompanionLifecycleReceivingState state, NativeCompanionAdvancementReceivingRequest r,
        INativeCompanionLifecycleReceivingAuthority authority, NativeCompanionAcquisitionLoss? loss)
    {
        if (r.RulesetId != catalog.RulesetId || r.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (r.ExpectedCharacterRevision != state.CharacterRevision ||
            r.ExpectedRelationshipRevision != state.Relationships.Revision ||
            !Matches(state.Individual, r.Individual))
            return Fail("stale-revision", "Current character, relationship or individual state changed.");
        if (!Id(r.EventId) || r.PreviousCharacterRevision < 0 ||
            r.PreviousCharacterRevision >= r.ExpectedCharacterRevision ||
            state.CharacterId.ToString("D") != state.Relationships.CharacterId ||
            state.Replacement is not null || r.NewBalances is not null &&
                (r.NewBalances.HitDice is null || r.NewBalances.Resources is null) ||
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, state.CharacterId,
                r.PreviousCharacterRevision, r.PriorAcquisitions) is not { } previous ||
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, state.CharacterId,
                state.CharacterRevision, state.Acquisitions) is not { } current)
            return Fail("invalid-acquisition-scope", "Exact prior and newly committed acquisition evidence required.");
        var oldIds = previous.Select(a => a.Identity).ToHashSet();
        var newIds = current.Select(a => a.Identity).ToHashSet();
        if (loss is null)
        {
            if (!oldIds.IsSubsetOf(newIds) || r.PriorAcquisitions.Any(old =>
                !state.Acquisitions.Any(next => next.ClassId == old.ClassId &&
                    next.ClassOccurrenceId == old.ClassOccurrenceId && next.ClassLevel >= old.ClassLevel &&
                    next.NonClass == old.NonClass)))
                return Fail("entitlement-transition-unresolved", "Loss or replacement of earned acquisitions requires its own procedure.");
            // A retained class-based advancement may progress even when
            // this level contains no new recipient feature acquisition.
        }
        else
        {
            // A real downward class milestone can remove applicable creature
            // development without removing any earned feature occurrence.
            // Accept only pure loss: no new tracks, higher levels or newly
            // earned acquisitions in this operation.
            bool SameTrack(NativeVerifiedRecipientAcquisitionProjection a, NativeVerifiedRecipientAcquisitionProjection b) =>
                a.ClassId == b.ClassId && a.ClassOccurrenceId == b.ClassOccurrenceId && a.NonClass == b.NonClass;
            bool lower = r.PriorAcquisitions.Any(old =>
                !state.Acquisitions.Any(next => SameTrack(old, next) && next.ClassLevel >= old.ClassLevel));
            if (!newIds.IsSubsetOf(oldIds) || !newIds.IsProperSubsetOf(oldIds) && !lower ||
                state.Acquisitions.Any(next => !r.PriorAcquisitions.Any(old =>
                    SameTrack(old, next) && old.ClassLevel >= next.ClassLevel)) ||
                r.NewBalances is not null || r.OtherNewBalances is not null ||
                loss.ReleaseRelationshipIds is null || loss.IndividualLosses is null ||
                loss.ReleaseRelationshipIds.Any(id => !Id(id)) ||
                loss.ReleaseRelationshipIds.Distinct(StringComparer.Ordinal).Count() != loss.ReleaseRelationshipIds.Count)
                return Fail("invalid-input", "A loss procedure must identify a pure removal or downward milestone and explicit dispositions.");
        }
        var target = state.Relationships.Maintained.SingleOrDefault(rel => rel.CreatureOccurrenceId == r.Individual.OccurrenceId);
        if (target is null || !RosterMatches(state, target.RelationshipId, r.Individual, r.OtherIndividualRevisions))
            return Fail("incomplete-roster-evidence", "Advancement requires complete maintained roster and exact individual revisions.");
        var others = state.OtherIndividuals ?? [];
        if (r.OtherNewBalances is { } balances && balances.Any(p =>
            !others.Any(e => e.Projection.OccurrenceId == p.Key) ||
            p.Value is null || p.Value.HitDice is null || p.Value.Resources is null))
            return Fail("invalid-input", "Additional initial balances must identify an actual other maintained individual.");
        var individuals = others.Append(state.Individual).ToDictionary(e => e.Projection.OccurrenceId, StringComparer.Ordinal);
        if (!NativeCompanionAdvancementTransition.TryStage(catalog, state, r, individuals,
                oldIds, newIds, loss is not null, out var nextIndividuals, out var progressed))
            return Fail("unresolved-advancement-evidence", "Complete, nontransferred prior and next advancement bindings required.");
        if (loss is null && oldIds.SetEquals(newIds) && !progressed)
            return Fail("no-new-acquisition", "No newly earned recipient grant or bound class progression change.");
        var nextState = state with
        {
            Individual = nextIndividuals[r.Individual.OccurrenceId],
            OtherIndividuals = others.Select(i => nextIndividuals[i.Projection.OccurrenceId]).ToArray()
        };
        // Existing surviving selections do not silently migrate. Removed
        // selections disappear with their source; redistribution is separate.
        if (!(r.PriorSelections ?? []).Where(s => newIds.Contains(s.Grant.Acquisition)).ToHashSet()
            .SetEquals((r.NextSelections ?? []).Where(s => oldIds.Contains(s.Grant.Acquisition))))
            return Fail("recipient-redistribution-required", "Surviving grant selections must remain unchanged.");
        if (loss is null ? !authority.AuthorizesAdvancement(catalog, state, r) :
            !authority.AuthorizesAcquisitionLoss(catalog, state, r, loss))
            return Fail("unauthorized", "The existing owner did not verify prior applied and current committed acquisitions.");
        var before = BindRoster(catalog, state, state.Relationships, state.Individual, r.PreviousCharacterRevision,
            r.PriorAcquisitions, r.PriorSelections);
        if (before.Status != "partial" || others.Append(state.Individual).Any(e =>
            !HasState(e, before.Creatures?.GetValueOrDefault(e.Projection.OccurrenceId))))
            return Fail("unresolved-individual-state", "All actual saved individuals must match the prior applied entitlements.");
        var proposedRoster = state.Relationships;
        var bases = new Dictionary<string, NativeEffectiveCreatureProjection>(StringComparer.Ordinal);
        if (loss is not null)
        {
            if (loss.ReleaseRelationshipIds.Any(id => !state.Relationships.Maintained.Any(rel => rel.RelationshipId == id)) ||
                loss.IndividualLosses.Any(p => !individuals.ContainsKey(p.Key) || p.Value is null ||
                    p.Value.Health is null && p.Value.Resources is null))
                return Fail("invalid-input", "Loss dispositions must identify existing maintained relationships and individuals.");
            var oldInvocations = NativeCompanionRecipientBinding.Entitlements(state.CharacterId, previous)
                .ToDictionary(e => e.OccurrenceId, StringComparer.Ordinal);
            var newInvocations = NativeCompanionRecipientBinding.Entitlements(state.CharacterId, current)
                .ToDictionary(e => e.OccurrenceId, StringComparer.Ordinal);
            var maintained = new List<NativeCompanionRelationship>();
            bool changed = false;
            foreach (var rel in state.Relationships.Maintained)
            {
                if (rel.InvocationOccurrenceIds.Any(id => !oldInvocations.ContainsKey(id)))
                    return Fail("invalid-acquisition-scope", "Prior attached invocation is absent from the restored history.");
                var remaining = rel.InvocationOccurrenceIds.Where(newInvocations.ContainsKey).ToArray();
                var nextIndividual = nextIndividuals[rel.CreatureOccurrenceId];
                var basis = nextIndividual.Advancement is { } advancement
                    ? NativeCreatureAdvancement.ProjectEvidence(catalog, advancement.Scope, advancement).Creature
                    : NativeEffectiveCreature.Resolve(catalog, nextIndividual.Projection);
                if (basis is not { Status: "partial" })
                    return Fail("unresolved-creature", "Independent creature basis unresolved.");
                bases.Add(rel.CreatureOccurrenceId, basis);
                var facts = NativeCompanionRecipientBinding.Facts(basis);
                var attached = remaining.Select(id => newInvocations[id]).ToArray();
                bool access = NativeCompanionRelationships.HasAccess(state.Relationships.CharacterId, facts, attached);
                bool release = loss.ReleaseRelationshipIds.Contains(rel.RelationshipId, StringComparer.Ordinal);
                if (!access && attached.Any(e => e.EstablishesAccess &&
                    NativeCompanionRelationships.Evaluate(e.Eligibility, facts) == NativeCompanionEligibilityStatus.Unresolved))
                    return Fail("unresolved-access", "Remaining access eligibility is unknown.");
                if (release == access)
                    return Fail("relationship-disposition-required",
                        "Loss of final access requires an explicit authorized release; surviving access is retained.");
                if (release) { changed = true; continue; }
                changed |= remaining.Length != rel.InvocationOccurrenceIds.Count;
                maintained.Add(remaining.Length == rel.InvocationOccurrenceIds.Count ? rel :
                    rel with { InvocationOccurrenceIds = remaining });
            }
            if (changed)
            {
                if (proposedRoster.Revision == long.MaxValue)
                    return Fail("stale-revision", "Relationship revision exhausted.");
                proposedRoster = proposedRoster with { Revision = proposedRoster.Revision + 1, Maintained = maintained.AsReadOnly() };
            }
        }
        var after = BindRoster(catalog, nextState, proposedRoster, nextState.Individual, state.CharacterRevision,
            state.Acquisitions, r.NextSelections);
        if (after.Status != (proposedRoster.Maintained.Count == 0 ? "unbound" : "partial"))
            return Fail(after.Status, "Current recipient projection unresolved.");
        NativeEffectiveCreatureProjection? Effective(string id) =>
            after.Creatures?.GetValueOrDefault(id) ?? (loss is not null &&
                !proposedRoster.Maintained.Any(rel => rel.CreatureOccurrenceId == id) ? bases.GetValueOrDefault(id) : null);
        var effective = Effective(r.Individual.OccurrenceId);
        foreach (var (id, individual) in individuals)
        {
            var electiveBalances = id == r.Individual.OccurrenceId ? r.NewBalances : r.OtherNewBalances?.GetValueOrDefault(id);
            if (!NativeCreatureElectives.ReconcilesInactive(individual.Advancement, nextIndividuals[id].Advancement,
                individual.Health, individual.Resources, electiveBalances?.HitDice, electiveBalances?.Resources))
                return Fail("retained-balance-required", "Inactive elective balances must be exactly retained or restored.");
        }
        var transition = ReceiveEntitlements(state.Individual, effective, r.NewBalances,
            loss?.IndividualLosses.GetValueOrDefault(r.Individual.OccurrenceId),
            r.IncreasedHitDice?.GetValueOrDefault(r.Individual.OccurrenceId));
        if (transition.Status != "resolved")
            return Fail(transition.Status, transition.Reason ?? "Entitlement change rejected.");
        var revisions = new List<NativeCombatExecutionRevision> {
            new("character", state.Relationships.CharacterId, state.CharacterRevision, state.CharacterRevision),
            new("companion-relationship", state.Relationships.CharacterId, state.Relationships.Revision, proposedRoster.Revision)
        };
        void AddAdvancementRevisions(NativeCompanionIndividualEvidence individual,
            NativeCreatureEntitlementTransition transition)
        {
            var id = individual.Projection.OccurrenceId;
            var next = nextIndividuals[id];
            revisions.Add(new("creature-state", id, individual.StateRevision,
                next.StateRevision != individual.StateRevision || transition.Resources is not null
                    ? individual.StateRevision + 1 : individual.StateRevision));
            revisions.Add(new("health", id, individual.Health.Revision,
                transition.Health?.Revision ?? individual.Health.Revision));
        }
        AddAdvancementRevisions(state.Individual, transition);
        var changes = new List<NativeCompanionIndividualEntitlementChange>();
        foreach (var other in others)
        {
            var id = other.Projection.OccurrenceId;
            var projected = Effective(id);
            var change = ReceiveEntitlements(other, projected, r.OtherNewBalances?.GetValueOrDefault(id),
                loss?.IndividualLosses.GetValueOrDefault(id), r.IncreasedHitDice?.GetValueOrDefault(id));
            if (change.Status != "resolved")
                return Fail(change.Status, change.Reason ?? "Additional individual entitlement change rejected.");
            AddAdvancementRevisions(other, change);
            changes.Add(new(projected!, change.Health, change.Resources));
        }
        if (!authority.CanClaimReceipts(state, [r.EventId]))
            return Fail("duplicate-event", "Advancement application receipt already claimed.");
        if (!NativeCreatureSynchronization.AddReads(catalog, NativeCreatureSynchronization.RosterEvidence(state), revisions))
            return Fail("unresolved-advancement-evidence", "Consistent external progression read dependencies required.");
        var candidate = new NativeCompanionLifecycleReceivingPlan("ready-for-owner-commit", proposedRoster,
            effective, after.Grants, NewReceiptIds: [r.EventId], Revisions: revisions.AsReadOnly(),
            EntitlementHealth: transition.Health, EntitlementResources: transition.Resources,
            OtherEntitlements: changes.Count == 0 ? null : changes.AsReadOnly(),
            NextAdvancements: r.NextAdvancements is null ? null : Array.AsReadOnly(r.NextAdvancements.ToArray()));
        return (loss is null ? authority.CanReceiveAdvancementAtomically(catalog, state, r, candidate) :
            authority.CanReceiveAcquisitionLossAtomically(catalog, state, r, loss, candidate)) ? candidate :
            Fail("owner-transaction-unavailable", "Acquisition entitlement changes and receipt require atomic receiving.");
    }

    internal static NativeCompanionLifecycleReceivingPlan Plan(NativeCatalogSnapshot catalog,
        NativeCompanionLifecycleReceivingState state, NativeCompanionLifecycleReceivingRequest r,
        INativeCompanionLifecycleReceivingAuthority authority, NativeCreatureEstablishmentPlan? creation = null)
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
        var releasing = operation == NativeCompanionLifecycleOperation.Release;
        var recovering = operation is NativeCompanionLifecycleOperation.Recover or NativeCompanionLifecycleOperation.Restore;
        if (state.CharacterId.ToString("D") != state.Relationships.CharacterId ||
            !Id(r.Command.EventId) || replacing != (state.Replacement is not null) ||
            recovering != (r.Recovery is not null) ||
            (state.CombatRecoveryState is null) != (r.CombatRecovery is null) ||
            (state.CombatRecoveryMappingRevision is null) != (r.CombatRecoveryMapping is null) ||
            r.CombatRecoveryMapping is not null && r.CombatRecovery is null ||
            r.CombatRecovery is not null && (!recovering || state.Individual.Health.CurrentHitPoints != 0) ||
            r.DepartingLoss is { } loss && (!replacing && !releasing ||
                loss.Health is null && loss.Resources is null) ||
            r.NewBalances is not null && (!acquisition && !replacing ||
                r.NewBalances.HitDice is null || r.NewBalances.Resources is null) ||
            r.Recovery is { } health && (!Id(health.EventId) || health.EventId == r.Command.EventId ||
                health.Operation is not (NativeHealthOperation.Heal or NativeHealthOperation.SpendHitDie or NativeHealthOperation.RecoverHitDice)) ||
            state.Replacement is { } independent && independent.Projection.OccurrenceId == state.Individual.Projection.OccurrenceId ||
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, state.CharacterId, state.CharacterRevision, state.Acquisitions)
                is not { } canonical)
            return Fail("invalid-input", "Exact owner scope and explicitly authorized lifecycle inputs required.");
        var entitlements = NativeCompanionRecipientBinding.Entitlements(state.CharacterId, canonical);
        var others = state.OtherIndividuals ?? [];
        if (!RosterMatches(state, r.Command.RelationshipId, r.Individual, r.OtherIndividualRevisions))
            return Fail("incomplete-roster-evidence", "Complete independent maintained individual snapshots and revisions required.");
        var current = state.Relationships.Maintained.SingleOrDefault(rel => rel.RelationshipId == r.Command.RelationshipId);
        if (acquisition ? current is not null || r.Command.ProposedRelationship?.CreatureOccurrenceId != r.Individual.OccurrenceId :
            current?.CreatureOccurrenceId != r.Individual.OccurrenceId)
            return Fail("invalid-individual", "The snapshot does not identify the current or proposed individual.");
        // An incoming already established individual may retain its own
        // same-character earned bindings. This is an explicit disposition,
        // not a grant, transfer, implicit establishment or resurrection.
        // Only the incoming occurrence is considered, never the departing
        // individual's source list or persistent balances.
        var incoming = acquisition ? state.Individual : replacing ? state.Replacement : null;
        var retainedBindings = r.RetainedIncomingAdvancementBindings ?? [];
        var incomingSources = incoming?.Advancement?.Sources ?? [];
        if (incomingSources.Any(s => s is null || NativeCreatureAdvancement.Read(catalog, s.DefinitionId) is null))
            return Fail("unresolved-advancement-evidence", "Incoming advancement source unresolved.");
        var dependent = incomingSources.Where(s => s.Retirement is null &&
            NativeCreatureAdvancement.Read(catalog, s.DefinitionId)!.Authority !=
                NativeCreatureAdvancementAuthorityKind.IndependentCreature).ToArray();
        if (retainedBindings.Any(id => !Id(id)) ||
            retainedBindings.Distinct(StringComparer.Ordinal).Count() != retainedBindings.Count ||
            !retainedBindings.ToHashSet(StringComparer.Ordinal).SetEquals(dependent.Select(s => s.OccurrenceId)) ||
            dependent.Any(s => NativeCreatureAdvancement.Read(catalog, s.DefinitionId)!.Authority !=
                    NativeCreatureAdvancementAuthorityKind.SynchronizedProgression &&
                (s.CharacterId != state.CharacterId || NativeCreatureAdvancement.Read(catalog, s.DefinitionId)!.Authority is not
                    (NativeCreatureAdvancementAuthorityKind.CharacterClass or NativeCreatureAdvancementAuthorityKind.CharacterFeature))))
            return Fail("advancement-transition-required", "Exact retained incoming character-derived and synchronized bindings required.");
        // Relationship departure is not itself a loss of an earned
        // source. Require its exact disposition, independently of the
        // incoming individual's bindings and the relationship grants.
        var departingSources = replacing || releasing ? state.Individual.Advancement?.Sources ?? [] : [];
        if (departingSources.Any(s => s is null || NativeCreatureAdvancement.Read(catalog, s.DefinitionId) is null))
            return Fail("unresolved-advancement-evidence", "Departing advancement source unresolved.");
        var departingDependent = departingSources.Where(s => s.Retirement is null &&
            NativeCreatureAdvancement.Read(catalog, s.DefinitionId)!.Authority !=
                NativeCreatureAdvancementAuthorityKind.IndependentCreature).ToArray();
        var dispositions = r.DepartingAdvancement ?? [];
        if (dispositions.Any(d => d is null || !Id(d.BindingOccurrenceId) || !Enum.IsDefined(d.Operation)) ||
            dispositions.Select(d => d.BindingOccurrenceId).Distinct(StringComparer.Ordinal).Count() != dispositions.Count ||
            !dispositions.Select(d => d.BindingOccurrenceId).ToHashSet(StringComparer.Ordinal)
                .SetEquals(departingDependent.Select(s => s.OccurrenceId)) ||
            departingDependent.Any(s => NativeCreatureAdvancement.Read(catalog, s.DefinitionId)!.Authority !=
                    NativeCreatureAdvancementAuthorityKind.SynchronizedProgression &&
                (s.CharacterId != state.CharacterId || NativeCreatureAdvancement.Read(catalog, s.DefinitionId)!.Authority is not
                    (NativeCreatureAdvancementAuthorityKind.CharacterClass or NativeCreatureAdvancementAuthorityKind.CharacterFeature))))
            return Fail("advancement-transition-required", "Exact disposition of every departing character-derived and synchronized binding required.");
        var removedBindings = dispositions.Where(d => d.Operation == NativeCompanionDepartingAdvancementOperation.Remove)
            .Select(d => d.BindingOccurrenceId).ToHashSet(StringComparer.Ordinal);
        if (removedBindings.Count > 0 && (state.Individual.StateRevision >= long.MaxValue - 1 ||
            departingDependent.Any(s => removedBindings.Contains(s.OccurrenceId) &&
                (!NativeCreatureAdvancement.SupportsAdditiveBinding(NativeCreatureAdvancement.Read(catalog, s.DefinitionId)!) ||
                    s.Suspension is not null || s.ElectiveReceipts is { Count: > 0 }))))
            return Fail("advancement-transition-required", "Removing a nonadditive source, retained balances or historical choices requires its explicit transition.");
        if (!authority.AuthorizesLifecycle(catalog, state, r))
            return Fail("unauthorized", "Existing owner did not verify exact lifecycle and incoming/departing source dispositions.");

        // Unchanged maintained bindings survive deployment, dismissal and
        // recovery. Departing sources are retained or removed exactly as
        // authorized, without transferring independent development.
        if (others.Any(other => other.Advancement is not null &&
                CurrentBasis(catalog, state, other) is not { Status: "partial" }))
            return Fail("advancement-transition-required", "Other advanced individuals require their owning settlement.");
        var baseCreature = CurrentBasis(catalog, state, state.Individual,
            independentOnly: acquisition && dependent.Length == 0);
        if (baseCreature is not { Status: "partial" })
            return Fail(state.Individual.Advancement is null ? "unresolved-creature" : "advancement-transition-required",
                "A resolved individual with compatible retained advancement is required.");
        NativeEffectiveCreatureProjection? newBase = null;
        if (state.Replacement is { } newIndividual)
        {
            newBase = CurrentBasis(catalog, state, newIndividual, independentOnly: dependent.Length == 0);
            if (newBase is not { Status: "partial" } ||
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
        NativeCompanionRosterProjection Bind(NativeCompanionRelationshipState roster, NativeCompanionIndividualEvidence individual,
            IReadOnlyList<NativeCompanionRecipientSelection>? selections)
            => BindRoster(catalog, state, roster, individual, state.CharacterRevision, state.Acquisitions, selections);
        var priorBinding = Bind(state.Relationships, state.Individual, r.PriorSelections);
        var before = acquisition ? baseCreature : priorBinding.Creatures?.GetValueOrDefault(state.Individual.Projection.OccurrenceId);
        if (priorBinding.Status != (state.Relationships.Maintained.Count == 0 ? "unbound" : "partial") ||
            !HasState(state.Individual, before))
            return Fail("unresolved-individual-state", "Current native entitlements must match the existing individual health and resource state.");

        // The departing individual retains independent state and receives
        // only its own explicitly authorized entitlement loss. Replacement
        // then receives the successor's applicable grants independently.
        var departingIndividual = state.Individual;
        var departingBase = baseCreature;
        if (removedBindings.Count != 0)
        {
            departingIndividual = RebaseIndividual(catalog, state.Individual, state.Individual.Projection);
            departingIndividual = departingIndividual with { Advancement = departingIndividual.Advancement! with
            {
                Sources = departingIndividual.Advancement!.Sources.Where(s => !removedBindings.Contains(s.OccurrenceId)).ToArray()
            }};
            var proposedBasis = CurrentBasis(catalog, state, departingIndividual);
            if (proposedBasis is not { Status: "partial" })
                return Fail("advancement-transition-required", "The departing individual's remaining foundation and sources must resolve.");
            departingBase = proposedBasis;
        }
        NativeCreatureEntitlementTransition? departure = null;
        if (replacing)
        {
            departure = ReceiveEntitlements(state.Individual, departingBase, null, r.DepartingLoss);
            if (departure.Status != "resolved")
                return Fail(departure.Status, departure.Reason ?? "Departing entitlement change rejected.");
        }
        var individual = state.Replacement ?? state.Individual;
        var individualBefore = replacing ? newBase : before;
        if (!HasState(individual, individualBefore))
            return Fail("unresolved-individual-state", "Replacement requires its own independently established individual state.");
        var after = Bind(relationship.State, individual, r.NextSelections);
        var effective = operation == NativeCompanionLifecycleOperation.Release ? departingBase :
            after.Creatures?.GetValueOrDefault(individual.Projection.OccurrenceId);
        if (after.Status != (relationship.State.Maintained.Count == 0 ? "unbound" : "partial"))
            return Fail(after.Status, "Proposed effective roster projection unresolved.");
        // A single targeted procedure must not silently transfer another
        // individual's applicable benefits. A deliberate redistribution
        // requires its own complete multi-recipient receiving procedure.
        if (others.Any(other => !UnchangedIndividual(other, priorBinding, after)))
            return Fail("other-recipient-transition-required", "Other maintained individual entitlements must remain unchanged.");
        var transition = ReceiveEntitlements(individual, effective, r.NewBalances, releasing ? r.DepartingLoss : null);
        if (transition.Status != "resolved")
            return Fail(transition.Status, transition.Reason ?? "Entitlement change rejected.");
        var entitlementHealth = transition.Health;
        var entitlementResources = transition.Resources;
        if ((entitlementHealth is not null || entitlementResources is not null) && !acquisition && !replacing && !releasing)
            return Fail("entitlement-transition-unresolved", "Separate explicitly authorized entitlement receiving is required.");

        NativeHealthResult? recovery = null;
        NativeCombatHealthExecutionPlan? composed = null;
        if (r.Recovery is { } recoveryCommand)
        {
            if (r.CombatRecovery is { } combat)
            {
                // Use the existing full health/condition/magic/event receiver.
                // The individual, source and exact operation must be identical;
                // no externally staged plan is accepted or applied twice.
                if (state.CombatRecoveryState is not { } healthState ||
                    healthState.Health != state.Individual.Health ||
                    combat.Recovery is not { } exact ||
                    exact.Health != recoveryCommand || exact.HealthOwnerId != r.Individual.OccurrenceId ||
                    (r.CombatRecoveryMapping is null
                        ? exact.TargetId != r.Individual.OccurrenceId
                        : r.CombatRecoveryMapping.Target is not { Kind: NativeCombatTargetKind.Creature,
                            ReceiverKind: NativeCombatDamageReceiverKind.OrdinaryHealth } mapped ||
                          mapped.ReceiverOwnerId != r.Individual.OccurrenceId || mapped.TargetId != exact.TargetId) ||
                    combat.Damage is not null || combat.CoupDeGrace is not null ||
                    recoveryCommand.Operation is not (NativeHealthOperation.Heal or NativeHealthOperation.SpendHitDie))
                    return Fail("invalid-input", "Exact current individual and ordinary recovery operation required.");
                if (authority is not INativeCombatHealthExecutionAuthority combatAuthority)
                    return Fail("receiver-required", "The existing composed health receiver must participate.");
                // Encounter actor identity can differ from the persistent
                // individual/health identity. Reuse the ordinary verified
                // target receiver for that mapping, preserving its read
                // revision and complete atomic gate. The identity-equal
                // legacy path still requires the existing health authority.
                if (r.CombatRecoveryMapping is { } mapping)
                {
                    if (authority is not INativeCombatTargetExecutionAuthority mappedAuthority)
                        return Fail("receiver-required", "The existing combat target mapping owner must participate.");
                    var staged = NativeCombatTargetExecution.PlanOrdinary(catalog, mapping,
                        state.CombatRecoveryMappingRevision!.Value, healthState, combat, mappedAuthority);
                    if (staged.Status != "ready-for-owner-commit" || staged.Ordinary is null)
                        return Fail(staged.Status, staged.Reason ?? "Mapped ordinary recovery rejected.");
                    composed = staged.Ordinary;
                }
                else composed = NativeCombatHealthExecution.Plan(catalog, healthState, combat, combatAuthority);
                if (composed.Status != "ready-for-owner-commit" || composed.Health is not { } healed ||
                    composed.Envelope is not { } envelope)
                    return Fail(composed.Status, composed.Reason ?? "Composed recovery rejected.");
                if (healed.OwnerId != r.Individual.OccurrenceId || healed.CurrentHitPoints <= 0 ||
                    composed.HealthCondition is not { Add: false } removed ||
                    removed.TargetId != exact.TargetId ||
                    envelope.NewReceiptIds.Contains(r.Command.EventId, StringComparer.Ordinal))
                    return Fail("invalid-input", "Exact recovery from zero and distinct lifecycle receipt required.");
                recovery = new("resolved", healed, healed.CurrentHitPoints, true);
            }
            else
            {
                recovery = NativeHealthResolution.Apply(state.Individual.Health, recoveryCommand, authority);
                if (recovery.Status != "resolved" || recovery.State is null)
                    return Fail(recovery.Status, recovery.Reason ?? "Ordinary health procedure rejected.");
                if (recovery.RecoveredFromZero)
                    return Fail("receiver-required", "Receive recovery from zero through the existing condition and health settlement.");
            }
        }

        var receipts = composed?.Envelope is { } composedEnvelope
            ? composedEnvelope.NewReceiptIds.Prepend(r.Command.EventId).ToArray()
            : r.Recovery is { } h ? new[] { r.Command.EventId, h.EventId } : [r.Command.EventId];
        if (creation is not null)
        {
            if (!Id(creation.NewReceiptId) || receipts.Contains(creation.NewReceiptId!, StringComparer.Ordinal))
                return Fail("duplicate-event", "Establishment and lifecycle receipts must be distinct.");
            receipts = receipts.Prepend(creation.NewReceiptId!).ToArray();
        }
        if (!authority.CanClaimReceipts(state, receipts))
            return Fail("duplicate-event", "Lifecycle, establishment or health receipt was already claimed.");
        var revisions = new List<NativeCombatExecutionRevision> {
            new("character", state.Relationships.CharacterId, state.CharacterRevision, state.CharacterRevision),
            new("companion-relationship", state.Relationships.CharacterId, state.Relationships.Revision, relationship.State.Revision),
            new("creature-state", r.Individual.OccurrenceId, state.Individual.StateRevision,
                removedBindings.Count != 0 || (replacing ? departure?.Resources : entitlementResources) is not null
                    ? state.Individual.StateRevision + 1 : state.Individual.StateRevision),
            new("health", r.Individual.OccurrenceId, state.Individual.Health.Revision,
                recovery?.State?.Revision ?? (replacing ? departure?.Health?.Revision : entitlementHealth?.Revision) ?? state.Individual.Health.Revision)
        };
        if (state.Replacement is { } successor)
        {
            revisions.Add(new("creature-state", successor.Projection.OccurrenceId, successor.StateRevision,
                entitlementResources is not null ? successor.StateRevision + 1 : successor.StateRevision));
            revisions.Add(new("health", successor.Projection.OccurrenceId, successor.Health.Revision,
                entitlementHealth?.Revision ?? successor.Health.Revision));
        }
        foreach (var other in others) AddIndividualRevisions(revisions, other);
        if (composed?.Envelope is { } recoveryEnvelope)
        {
            foreach (var dependency in recoveryEnvelope.Revisions)
            {
                var existing = revisions.SingleOrDefault(v =>
                    v.Domain == dependency.Domain && v.OwnerId == dependency.OwnerId);
                if (existing is null) revisions.Add(dependency);
                else if (existing != dependency)
                    return Fail("stale-revision", "Composed recovery conflicts with an existing lifecycle dependency.");
            }
        }
        var changedAdvancements = new List<NativeCompanionIndividualEvidence>();
        if (removedBindings.Count != 0)
            changedAdvancements.Add(departingIndividual);
        else if ((replacing ? departure?.Resources : entitlementResources) is not null &&
            state.Individual.Advancement is not null)
            changedAdvancements.Add(RebaseIndividual(catalog, state.Individual, state.Individual.Projection));
        if (state.Replacement is { Advancement: not null } advancedSuccessor && entitlementResources is not null)
            changedAdvancements.Add(RebaseIndividual(catalog, advancedSuccessor, advancedSuccessor.Projection));
        NativeCompanionCreatedIndividual? created = null;
        if (creation is not null)
        {
            var fresh = creation.Individual!.Scope;
            if ((!acquisition && !replacing) || fresh.OccurrenceId != individual.Projection.OccurrenceId ||
                !creation.RequiresUnusedOccurrence || individual.StateRevision != 0 || individual.Health.Revision != 0)
                return Fail("invalid-input", "Compound operation requires the exact staged fresh individual.");
            var finalIndividual = changedAdvancements.SingleOrDefault(i => i.Projection.OccurrenceId == fresh.OccurrenceId)
                ?? individual;
            if (entitlementResources is not null && finalIndividual.StateRevision == individual.StateRevision)
                return Fail("unresolved-advancement-evidence", "Created individual's advancement revision must include entitlement changes.");
            finalIndividual = finalIndividual with
            {
                Health = entitlementHealth ?? individual.Health,
                Resources = entitlementResources ?? individual.Resources
            };
            if (!HasState(finalIndividual, effective))
                return Fail("unresolved-individual-state", "Final created individual entitlements must match its effective projection.");
            created = new(fresh, finalIndividual);
            // New identity is an unused-occurrence dependency; there is
            // no prior creature-state or health revision to compare.
            revisions.RemoveAll(v => v.OwnerId == fresh.OccurrenceId && v.Domain is "creature-state" or "health");
            foreach (var dependency in creation.Revisions ?? [])
            {
                var existing = revisions.SingleOrDefault(v => v.Domain == dependency.Domain && v.OwnerId == dependency.OwnerId);
                if (existing is null) revisions.Add(dependency);
                else if (existing != dependency)
                    return Fail("stale-revision", "Establishment dependency conflicts with lifecycle read set.");
            }
            changedAdvancements.RemoveAll(i => i.Projection.OccurrenceId == fresh.OccurrenceId);
            entitlementHealth = null;
            entitlementResources = null;
        }
        if (!NativeCreatureSynchronization.AddReads(catalog, NativeCreatureSynchronization.RosterEvidence(state), revisions))
            return Fail("unresolved-advancement-evidence", "Consistent external progression read dependencies required.");
        var candidate = new NativeCompanionLifecycleReceivingPlan("ready-for-owner-commit", relationship.State,
            operation == NativeCompanionLifecycleOperation.Release ? null : effective, after.Grants, recovery,
            replacing || operation == NativeCompanionLifecycleOperation.Release ? r.Individual.OccurrenceId : null,
            Array.AsReadOnly(receipts), revisions.AsReadOnly(), EntitlementHealth: entitlementHealth,
            EntitlementResources: entitlementResources,
            DepartingEntitlements: departure is { } departed && (departed.Health is not null || departed.Resources is not null)
                ? new(departingBase, departed.Health, departed.Resources) : null, ComposedRecovery: composed,
            NextAdvancements: ChangedAdvancements(changedAdvancements.ToArray()), CreatedIndividual: created);
        return authority.CanReceiveAtomically(catalog, state, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Lifecycle, procedure costs and all applicable owners must receive atomically.");
    }
}
