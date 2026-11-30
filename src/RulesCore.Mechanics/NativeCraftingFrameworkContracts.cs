using System.Text.Json;

namespace RulesCore.Mechanics;

// Internal native extension contracts. These are not HTTP request DTOs or
// evidence of ownership. Only the authoritative host may construct context.
public enum NativeCraftingSubsystem { Manufacturing, Enchanting, Cooking }
public sealed record NativeCraftingRoute(string ProcedureId, NativeCraftingSubsystem Subsystem, bool Deferred);
public enum NativeCraftingExecutionKind { Immediate, Persistent }
public enum NativeCraftingPlanStatus { Unresolved, Ineligible, NeedsInput, Resolved, AlreadyCommitted }
public enum NativeCraftingProductKind { Intermediate, Final, Recovery }

public sealed record NativeCraftingReference(string DefinitionId, string SourceId, string Revision);
public sealed record NativeCraftingRequirementOption(string MechanicKey, string SubjectId,
    string ParticipantRole, int MinimumRanks = 0, bool RequiresProficiency = false);
public sealed record NativeCraftingRequirement(string Id, NativeCraftingRequirementOption Default,
    IReadOnlyDictionary<string, NativeCraftingRequirementOption>? Alternatives = null);
public sealed record NativeCraftingTransition(string From, string To);
public sealed record NativeCraftingProcedureDescriptor(
    string Id, NativeCraftingSubsystem Subsystem, NativeCraftingExecutionKind Execution,
    IReadOnlySet<string> RequirementKeys, IReadOnlySet<string> ParameterKeys,
    IReadOnlySet<string> ParticipantRoles, IReadOnlySet<string> InputKeys,
    IReadOnlySet<string> SubstitutableRequirementKeys, IReadOnlySet<string> ChildProcedures,
    IReadOnlyList<NativeCraftingTransition> Transitions,
    IReadOnlySet<string>? RequiredParticipantRoles = null);
public sealed record NativeCraftingRecipe(
    NativeCraftingReference Reference, string ProcedureId,
    IReadOnlyList<NativeCraftingRequirement> Requirements,
    IReadOnlyDictionary<string, JsonElement> Parameters);

// References point to general item/material/effect definitions or authorized
// table definitions. No separate inventory, effect or progression catalog.
public sealed record NativeCraftingProperty(string PropertyId, NativeCraftingReference Definition,
    string SourceOccurrenceId, JsonElement? Value = null);
public sealed record NativeCraftingQuirkDefinition(NativeCraftingReference Reference,
    IReadOnlyList<NativeCraftingReference> EffectDefinitions);
public sealed record NativeCraftingQuirkOccurrence(string OccurrenceId,
    NativeCraftingReference Definition, string OriginKind, string OriginId,
    IReadOnlyList<NativeCraftingProperty> Properties);
public sealed record NativeCraftingProduct(string ProductId, NativeCraftingReference Definition,
    long Quantity, NativeCraftingProductKind Kind,
    IReadOnlyList<NativeCraftingProperty> Properties,
    IReadOnlyList<NativeCraftingQuirkOccurrence> Quirks,
    string? RecoverySourceId = null);
public sealed record NativeCraftingHolding(string HoldingId, NativeCraftingReference Definition,
    long AvailableQuantity);
// Retained quantity is a subset of consumed quantity, not a second deduction.
public sealed record NativeCraftingResourceUse(string UseId, string HoldingId,
    long ConsumedQuantity, long RetainedQuantity = 0);

public sealed record NativeCraftingRequest(string RulesetId, string Fingerprint,
    string CharacterId, long StateRevision, Guid OperationId, string RecipeId,
    string RecipeRevision, string? ActivityId = null);
public sealed record NativeCraftingParticipant(string CharacterId, long StateRevision,
    NativeCharacterRequest Character, IReadOnlyDictionary<string, NativeCompetencyTrainingState> Competencies);
public sealed record NativeCraftingVerifiedContext(string RulesetId, string Fingerprint,
    string CharacterId, long StateRevision, string AuthorityEvidenceId,
    IReadOnlyDictionary<string, NativeCraftingParticipant> Participants,
    IReadOnlyDictionary<string, NativeCraftingHolding> Holdings,
    IReadOnlySet<Guid> CommittedOperations, string? ActivityState = null,
    string? ActivityId = null, IReadOnlyList<NativeCraftingVerifiedInput>? Inputs = null);
public sealed record NativeCraftingInvocation(string Id, string RecipeId, string RecipeRevision,
    IReadOnlyDictionary<string, string>? Substitutions = null);
public enum NativeCraftingInputOrigin { VerifiedEvent, VerifiedChoice, ManualAdjudication }
public sealed record NativeCraftingVerifiedInput(string InvocationId, string Key,
    string EvidenceId, NativeCraftingInputOrigin Origin, JsonElement Value);
public sealed record NativeCraftingParticipantRevision(string Role, string CharacterId, long StateRevision);
public sealed record NativeCraftingInput(string Key, string Kind, string? Prompt = null);
public sealed record NativeCraftingRequirementDecision(bool? Satisfied, string? EvidenceId = null);
public sealed record NativeCraftingStep(
    NativeCraftingPlanStatus Status, string Outcome,
    IReadOnlyList<NativeCraftingResourceUse> Resources,
    IReadOnlyList<NativeCraftingProduct> Products,
    IReadOnlyList<NativeCraftingInput> RequiredInputs,
    string? NextState = null);
public sealed record NativeCraftingInvocationEvidence(string InvocationId,
    NativeCraftingReference Recipe, string ProcedureId,
    IReadOnlyDictionary<string, string> Substitutions,
    IReadOnlyDictionary<string, string> RequirementEvidence);
public sealed record NativeCraftingPlan(
    int ContractVersion, NativeCraftingRequest Request, string? AuthorityEvidenceId,
    NativeCraftingPlanStatus Status, string Outcome,
    IReadOnlyList<NativeCraftingInvocationEvidence> Invocations,
    IReadOnlyList<NativeCraftingResourceUse> Resources,
    IReadOnlyList<NativeCraftingProduct> Products,
    IReadOnlyList<NativeCraftingInput> RequiredInputs,
    string? PreviousState = null, string? NextState = null,
    IReadOnlyList<NativeCraftingParticipantRevision>? ParticipantRevisions = null);

// Implemented by the character/table-owning host, not by client DTOs.
// Load must independently check access and resolve exact revisions, receipts,
// inventory and participant entitlements; GetRecipe must verify publication or
// table authorship/access and the exact immutable recipe revision.
public interface INativeCraftingAuthority
{
    NativeCraftingVerifiedContext? Load(NativeCraftingRequest request);
    NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext context, string recipeId);
}

public interface INativeCraftingProcedure
{
    NativeCraftingProcedureDescriptor Descriptor { get; }
    // Non-competency mechanics are resolved by the native procedure, using
    // verified inputs and existing native resolvers. Unknown mechanics => null.
    NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
        NativeCraftingRequirementOption requirement);
    NativeCraftingStep Resolve(NativeCraftingScope scope);
}
