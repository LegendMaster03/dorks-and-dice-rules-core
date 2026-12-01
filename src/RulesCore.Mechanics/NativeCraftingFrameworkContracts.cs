using System.Text.Json;

namespace RulesCore.Mechanics;

// Internal native extension contracts, never client assertions of authority.
public enum NativeCraftingSubsystem { Manufacturing, Enchanting, Cooking }
public sealed record NativeCraftingRoute(string ProcedureId, NativeCraftingSubsystem Subsystem, bool Deferred);
public enum NativeCraftingExecutionKind { Immediate, Persistent }
public enum NativeCraftingPlanStatus { Unresolved, Ineligible, NeedsInput, Resolved, AlreadyCommitted }
public enum NativeCraftingProductKind { Intermediate, Final, Recovery }
public enum NativeCraftingDefinitionKind { Recipe, Technique }
public enum NativeCraftingParticipantQuantifier { Any, All, Collective }
public enum NativeCraftingRoleScopeKind { Explicit, Activity, Parent }
public enum NativeCraftingRequirementPhase { Initiation, Execution, Stage, Completion }
// A resolved operation is not necessarily a completed stage, batch, invocation or activity.
public enum NativeCraftingCompletionKind { Operation, Stage, Batch, Invocation, Activity }

public sealed record NativeCraftingReference(string DefinitionId, string SourceId, string Revision);
public sealed record NativeCraftingSelection(string? ProcedureId = null, NativeCraftingReference? Definition = null);
public sealed record NativeCraftingRequirementOption(string MechanicKey, string SubjectId,
    string ParticipantRole, int MinimumRanks = 0, bool RequiresProficiency = false,
    NativeCraftingParticipantQuantifier Quantifier = NativeCraftingParticipantQuantifier.Any,
    int MinimumParticipants = 1, int? MaximumParticipants = null,
    string? ContributionKey = null);
public sealed record NativeCraftingContextualSubstitution(string ParentProcedureId,
    NativeCraftingRequirementOption Replacement);
// Requirements are ANDed; options within one requirement are an explicit OR.
// Contextual substitutions are separate from ordinary qualification choices.
public sealed record NativeCraftingRequirement(string Id, NativeCraftingRequirementOption Default,
    IReadOnlyDictionary<string, NativeCraftingRequirementOption>? Alternatives = null,
    IReadOnlyDictionary<string, NativeCraftingContextualSubstitution>? ContextualSubstitutions = null,
    NativeCraftingRequirementPhase Phase = NativeCraftingRequirementPhase.Initiation,
    string? PhaseKey = null, NativeCraftingCompletionKind? CompletionBoundary = null);
public sealed record NativeCraftingTransition(string? From, string To);
public sealed record NativeCraftingProcedureDescriptor(
    string Id, NativeCraftingSubsystem Subsystem, IReadOnlySet<NativeCraftingExecutionKind> SupportedExecutions,
    IReadOnlySet<string> RequirementKeys, IReadOnlySet<string> ParameterKeys,
    IReadOnlySet<string> ParticipantRoles, IReadOnlySet<string> InputKeys,
    IReadOnlySet<string> SubstitutableRequirementKeys, IReadOnlySet<string> ChildProcedures,
    IReadOnlyList<NativeCraftingTransition> Transitions,
    IReadOnlySet<string>? RequiredParticipantRoles = null,
    IReadOnlyList<NativeCraftingRequirement>? MandatoryRequirements = null,
    IReadOnlySet<string>? ContributionKeys = null,
    IReadOnlySet<string>? InheritableParticipantRoles = null,
    IReadOnlyDictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>>? SupportedRequirementPhases = null,
    IReadOnlySet<string>? ReusableEvidenceInputKeys = null,
    IReadOnlySet<string>? CompletionLifecycleStates = null,
    bool AllowsPartialBatchOutputs = false);
public sealed record NativeCraftingRecipe(
    NativeCraftingReference Reference, string ProcedureId,
    IReadOnlyList<NativeCraftingRequirement> Requirements,
    IReadOnlyDictionary<string, JsonElement> Parameters,
    NativeCraftingDefinitionKind Kind = NativeCraftingDefinitionKind.Recipe);

// References point to general item/material/effect definitions or authorized
// table definitions. No separate inventory, effect or progression catalog.
public sealed record NativeCraftingProperty(string PropertyId, NativeCraftingReference Definition,
    string SourceOccurrenceId, JsonElement? Value = null);
public sealed record NativeCraftingQuirkDefinition(NativeCraftingReference Reference,
    IReadOnlyList<NativeCraftingReference> EffectDefinitions);
public sealed record NativeCraftingQuirkOccurrence(string OccurrenceId,
    NativeCraftingReference Definition, string OriginKind, string OriginId,
    IReadOnlyList<NativeCraftingProperty> Properties, string? ProducerReceiptId = null);
public sealed record NativeCraftingProduct(string ProductId, NativeCraftingReference Definition,
    long Quantity, NativeCraftingProductKind Kind,
    IReadOnlyList<NativeCraftingProperty> Properties,
    IReadOnlyList<NativeCraftingQuirkOccurrence> Quirks,
    string? RecoverySourceId = null,
    IReadOnlyList<NativeCraftingProductionReceipt>? ProductionReceipts = null,
    IReadOnlyList<string>? ApplicableAllowanceReceiptIds = null);
public sealed record NativeCraftingHolding(string HoldingId, NativeCraftingReference Definition,
    long AvailableQuantity);
// Retained quantity is a subset of consumed quantity, not a second deduction.
public sealed record NativeCraftingResourceUse(string UseId, string HoldingId,
    long ConsumedQuantity, long RetainedQuantity = 0);

// Unique character identity is independent of role assignment. All participants
// and their capabilities must be independently authorized by the host.
public sealed record NativeCraftingParticipant(string CharacterId, long StateRevision,
    NativeCharacterRequest Character, IReadOnlyDictionary<string, NativeCompetencyTrainingState> Competencies,
    string EvidenceId);
public sealed record NativeCraftingParticipantRevision(string CharacterId, long StateRevision);
public sealed record NativeCraftingParticipantEvidence(string CharacterId, long StateRevision, string EvidenceId);
public sealed record NativeCraftingRoleAssignment(string Role, string CharacterId);
// Authority binds each explicit scope to the exact invocation and verifies its
// members/role. Missing scope preserves activity-wide assignment for that role.
public sealed record NativeCraftingInvocationRoleScope(string InvocationId, string Role,
    NativeCraftingRoleScopeKind Kind, IReadOnlyList<string> CharacterIds, string EvidenceId);
public sealed record NativeCraftingContributionAssignment(string InvocationId, string Key,
    string Role, string CharacterId, string EvidenceId);
public sealed record NativeCraftingQualificationChoice(string InvocationId, string RequirementId,
    string OptionId, string EvidenceId);

// Procedure-owned progress is a bounded, versioned object. Lifecycle, identity,
// revision and committed consequence ledger are independently enforced.
public sealed record NativeCraftingIntermediate(string InvocationId, NativeCraftingProduct Product,
    string ProcedureId, NativeCraftingReference? Definition);
public sealed record NativeCraftingIntermediateUse(string UseId, string InvocationId, string ProductId, long Quantity);
// Root-only inventory transfer; the framework derives the award from the exact
// producer-pinned intermediate and debits its quantity through the existing ledger.
public sealed record NativeCraftingIntermediateTransfer(string UseId, string InvocationId,
    string ProductId, long Quantity, string OutputProductId);
public sealed record NativeCraftingIntermediatePublication(NativeCraftingIntermediateTransfer Transfer,
    NativeCraftingIntermediate Source, NativeCraftingProduct Product);
// Exact, singular additive transformation. The original producer and internal
// identity remain pinned; Foundation validates the complete before projection.
public sealed record NativeCraftingIntermediateChange(string ChangeId,
    NativeCraftingIntermediate Expected, NativeCraftingProduct Result);
public sealed record NativeCraftingIntermediateTransformation(string InvocationId,
    NativeCraftingReference? Definition, NativeCraftingIntermediateChange Change);
public sealed record NativeCraftingActivityState(string ActivityId, long Revision,
    string ProcedureId, NativeCraftingReference? Definition, string Lifecycle,
    int SchemaVersion, JsonElement Progress, IReadOnlyList<string> CommittedConsequenceIds,
    IReadOnlyList<NativeCraftingIntermediate> Intermediates,
    string RulesetId, string Fingerprint, string CharacterId,
    IReadOnlyList<NativeCraftingRequirementReceipt>? RequirementReceipts = null,
    IReadOnlyList<NativeCraftingStagedItemChange>? StagedItemChanges = null);
public sealed record NativeCraftingActivityUpdate(string Lifecycle, int SchemaVersion, JsonElement Progress);

// General resource arithmetic is NativeResourceResolution; this envelope binds
// a specific authorized owner/pool and its source evidence to a root plan.
public sealed record NativeCraftingResourcePool(string CharacterId, NativeResource Resource, string EvidenceId);
public sealed record NativeCraftingSpellExpenditure(string EventId, string CharacterId,
    string ResourceId, int Amount, NativeCraftingReference Spell, string EvidenceId);
public sealed record NativeCraftingPoolSpend(string UseId, string CharacterId, string ResourceId,
    int Amount, string? SpellEventId = null);
public sealed record NativeCraftingPoolChange(NativeCraftingPoolSpend Spend, NativeResourceChange Change,
    string EvidenceId, NativeCraftingSpellExpenditure? Spell = null);

// A full resulting property/quirk projection for the same item occurrence.
// This is an integration boundary, not a general item mutation engine.
public sealed record NativeCraftingExistingItem(string HoldingId, long Revision, NativeCraftingProduct Product);
public sealed record NativeCraftingItemChange(string ChangeId, string HoldingId, long ExpectedRevision,
    NativeCraftingProduct Result);
// A child-produced change awaiting root publication, not an inventory mutation.
// The root persists this projection and its producing invocation/source atomically.
public sealed record NativeCraftingStagedItemChange(string InvocationId, string ProcedureId,
    NativeCraftingReference? Definition, string ParentInvocationId, NativeCraftingItemChange Change);

public sealed record NativeCraftingRequest(string RulesetId, string Fingerprint,
    string CharacterId, long StateRevision, Guid OperationId, NativeCraftingSelection Selection,
    string? ActivityId = null, long? ActivityRevision = null,
    IReadOnlyList<NativeCraftingParticipantRevision>? ParticipantRevisions = null);
public sealed record NativeCraftingVerifiedContext(string RulesetId, string Fingerprint,
    string CharacterId, long StateRevision, string AuthorityEvidenceId,
    IReadOnlyDictionary<string, NativeCraftingParticipant> Participants,
    IReadOnlyDictionary<string, NativeCraftingHolding> Holdings,
    IReadOnlySet<Guid> CommittedOperations, IReadOnlyList<NativeCraftingRoleAssignment> Roles,
    string? ActivityId = null, NativeCraftingActivityState? Activity = null,
    IReadOnlyList<NativeCraftingVerifiedInput>? Inputs = null,
    IReadOnlyList<NativeCraftingQualificationChoice>? QualificationChoices = null,
    IReadOnlyList<NativeCraftingContributionAssignment>? Contributions = null,
    IReadOnlyDictionary<string, JsonElement>? Configuration = null,
    IReadOnlyList<NativeCraftingResourcePool>? ResourcePools = null,
    IReadOnlyList<NativeCraftingSpellExpenditure>? SpellExpenditures = null,
    IReadOnlyList<NativeCraftingExistingItem>? ExistingItems = null,
    IReadOnlyList<NativeCraftingInvocationRoleScope>? InvocationRoles = null,
    IReadOnlyList<NativeCraftingInputEventUse>? PriorInputEventUses = null);
// Handler-facing snapshot deliberately excludes raw authority inputs, event-use records and receipts for other invocations.
public sealed record NativeCraftingScopeContext(string RulesetId, string Fingerprint,
    string CharacterId, long StateRevision, string? ActivityId, NativeCraftingActivityState? Activity,
    IReadOnlyDictionary<string, NativeCraftingHolding> Holdings,
    IReadOnlyList<NativeCraftingResourcePool> ResourcePools,
    IReadOnlyList<NativeCraftingExistingItem> ExistingItems,
    IReadOnlyList<NativeCraftingSpellExpenditure> SpellExpenditures);
public sealed record NativeCraftingInvocation(string Id, NativeCraftingSelection Selection,
    IReadOnlyDictionary<string, string>? Substitutions = null,
    IReadOnlyDictionary<string, JsonElement>? Parameters = null);
public enum NativeCraftingInputOrigin { VerifiedEvent, VerifiedChoice, ManualAdjudication }
// An occurrence is distinct from the supported input type. A stable event ID
// identifies the underlying independently verified event, not the proof envelope.
public sealed record NativeCraftingInputContext(string? RequirementId = null,
    string? RequirementOccurrenceId = null, string? PhaseKey = null, JsonElement? MechanicalContext = null);
public sealed record NativeCraftingInputBinding(string? ParticipantRole = null,
    string? CharacterId = null, string? ContributionKey = null, NativeCraftingInputContext? Context = null);
public sealed record NativeCraftingVerifiedInput(string InvocationId, string Key,
    string EvidenceId, NativeCraftingInputOrigin Origin, JsonElement Value,
    string? ParticipantRole = null, string? CharacterId = null, string? ContributionKey = null,
    string OccurrenceId = "default", string? EventId = null, NativeCraftingInputContext? Context = null);
// Authority supplies prior event use for events in the current evidence set.
// Hosts atomically persist/merge resolved event use across root activities.
public sealed record NativeCraftingInputEventUse(string EventId, bool Exclusive);
public sealed record NativeCraftingInputOccurrence(string Key, string OccurrenceId,
    NativeCraftingInputBinding Binding, NativeCraftingInputOrigin Origin, string EvidenceId);
public sealed record NativeCraftingInput(string Key, string Kind, string? Prompt = null,
    IReadOnlyList<string>? Options = null, string OccurrenceId = "default",
    NativeCraftingInputBinding? Binding = null, string? InvocationId = null);
public sealed record NativeCraftingRequirementCheckpoint(NativeCraftingRequirementPhase Phase,
    string OccurrenceId, string? PhaseKey = null, NativeCraftingCompletionKind? CompletionBoundary = null);
public sealed record NativeCraftingRequirementOccurrenceContext(string InvocationId, string RequirementId,
    NativeCraftingRequirementPhase Phase, string OccurrenceId, string? PhaseKey,
    IReadOnlyList<NativeCraftingContributionAssignment> Contributions,
    IReadOnlyList<NativeCraftingVerifiedInput> Inputs, NativeCraftingCompletionKind? CompletionBoundary = null);
// Pending evidence is distinct from false or unresolved mechanics. Requests use
// the same supported input occurrence contract as ordinary procedure interaction.
public sealed record NativeCraftingRequirementDecision(bool? Satisfied, string? EvidenceId = null,
    IReadOnlyList<NativeCraftingInput>? RequiredInputs = null);
// False is confirmed failure; null with RequiredInputs awaits evidence; null
// without requests is unresolved. Neither pending nor unresolved authorizes effects.
public sealed record NativeCraftingRequirementOutcome(string InvocationId, string RequirementId,
    NativeCraftingRequirementPhase Phase, string OccurrenceId, string? PhaseKey,
    NativeCraftingRequirementOption Option, IReadOnlyList<string> ParticipantIds,
    bool? Satisfied, string? EvidenceId,
    IReadOnlyList<NativeCraftingVerifiedInput>? Inputs = null, bool PreviouslyCommitted = false,
    NativeCraftingCompletionKind? CompletionBoundary = null,
    IReadOnlyList<NativeCraftingInput>? RequiredInputs = null);
// Saved only by the root transaction. Source and procedure bind a receipt to
// the exact selected definition, including a recipe-free invocation.
public sealed record NativeCraftingRequirementReceipt(string ProcedureId, NativeCraftingReference? Definition,
    NativeCraftingRequirementOutcome Outcome, string? ParentInvocationId = null,
    string? ChoiceId = null, string? ChoiceEvidenceId = null, string? SubstitutionId = null);
public sealed record NativeCraftingStep(
    NativeCraftingPlanStatus Status, string Outcome,
    IReadOnlyList<NativeCraftingResourceUse> Resources,
    IReadOnlyList<NativeCraftingProduct> Products,
    IReadOnlyList<NativeCraftingInput> RequiredInputs,
    NativeCraftingActivityUpdate? ActivityUpdate = null,
    JsonElement? ComposedProgress = null,
    IReadOnlyList<NativeCraftingPoolSpend>? PoolSpends = null,
    IReadOnlyList<NativeCraftingItemChange>? ItemChanges = null,
    IReadOnlyList<NativeCraftingIntermediateUse>? IntermediateUses = null,
    NativeCraftingCompletionKind? Completion = null,
    IReadOnlyList<string>? ReleaseItemChangeIds = null,
    IReadOnlyList<string>? DiscardItemChangeIds = null,
    IReadOnlyList<NativeCraftingIntermediateTransfer>? IntermediateTransfers = null,
    IReadOnlyList<NativeCraftingIntermediateChange>? IntermediateChanges = null);
public sealed record NativeCraftingInvocationEvidence(string InvocationId,
    NativeCraftingReference? Definition, string ProcedureId, NativeCraftingExecutionKind Execution,
    IReadOnlyDictionary<string, string> Substitutions,
    IReadOnlyDictionary<string, string> RequirementEvidence,
    IReadOnlyDictionary<string, string> QualificationChoices,
    IReadOnlyList<NativeCraftingContributionAssignment> Contributions,
    IReadOnlyList<NativeCraftingVerifiedInput> Inputs,
    IReadOnlyList<NativeCraftingRoleAssignment>? EffectiveRoles = null,
    IReadOnlyList<NativeCraftingInvocationRoleScope>? RoleScopes = null,
    NativeCraftingCompletionKind? Completion = null);
public sealed record NativeCraftingPlan(
    int ContractVersion, NativeCraftingRequest Request, string? AuthorityEvidenceId,
    NativeCraftingPlanStatus Status, string Outcome,
    IReadOnlyList<NativeCraftingInvocationEvidence> Invocations,
    IReadOnlyList<NativeCraftingResourceUse> Resources,
    IReadOnlyList<NativeCraftingProduct> Products,
    IReadOnlyList<NativeCraftingInput> RequiredInputs,
    NativeCraftingActivityState? NextActivity = null,
    IReadOnlyList<NativeCraftingParticipantRevision>? ParticipantRevisions = null,
    IReadOnlyList<NativeCraftingPoolChange>? PoolChanges = null,
    IReadOnlyList<NativeCraftingItemChange>? ItemChanges = null,
    IReadOnlyList<NativeCraftingIntermediateUse>? IntermediateUses = null,
    IReadOnlyList<NativeCraftingParticipantEvidence>? ParticipantEvidence = null,
    IReadOnlyList<NativeCraftingRoleAssignment>? RoleAssignments = null,
    IReadOnlyList<NativeCraftingRequirementOutcome>? RequirementOutcomes = null,
    IReadOnlyList<NativeCraftingVerifiedInput>? ConsumedInputs = null,
    IReadOnlyList<NativeCraftingInputEventUse>? InputEventUses = null,
    IReadOnlyList<NativeCraftingStagedItemChange>? PublishedComposedItemChanges = null,
    IReadOnlyList<NativeCraftingStagedItemChange>? DiscardedComposedItemChanges = null,
    IReadOnlyList<NativeCraftingIntermediatePublication>? PublishedIntermediates = null,
    IReadOnlyList<NativeCraftingIntermediateTransformation>? IntermediateTransformations = null);

// Load verifies access, all participant revisions, exact saved activity (or
// absence for a new ID), receipts, holdings, invocation roles, performance,
// input and spell-event evidence. Input occurrence, underlying event, performer,
// contribution and mechanical context must all be independently verified. A role assignment's evidence must authorize
// the exact invocation, actor and role, not merely access to the character.
// GetRecipe must retrieve the EXACT authorized source and revision, not latest.
public interface INativeCraftingAuthority
{
    NativeCraftingVerifiedContext? Load(NativeCraftingRequest request);
    NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext context, NativeCraftingReference reference);
}

public interface INativeCraftingProcedure
{
    NativeCraftingProcedureDescriptor Descriptor { get; }
    // Determines execution from verified configuration and definition, not a
    // client-selected mode. Null means unresolved mechanics.
    NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope);
    // Determine the checkpoints applicable to the attempted operation from
    // authorized configuration and progress, independently of Resolve. Null
    // means applicability is unresolved; an empty list means no timed checkpoint.
    IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope);
    NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
        NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
        NativeCraftingRequirementOccurrenceContext occurrence);
    NativeCraftingStep Resolve(NativeCraftingScope scope);
}
