namespace RulesCore.Mechanics;

public enum NativeCompanionLifecycleOperation
{
    Acquire, Bond, Deploy, Withdraw, Dismiss, Return, Recover, Restore, Replace, Release
}

/// <summary>Owner-loaded relationship snapshot, not a second persistence authority.
/// Individual state is referenced by CreatureOccurrenceId and is not owned here.</summary>
public sealed record NativeCompanionRelationshipState(string CharacterId, long Revision,
    IReadOnlyList<NativeCompanionRelationship> Maintained);

public enum NativeCompanionManifestationContinuity { RetainIndividual }

public sealed record NativeCompanionLifecycleProcedure(string Id, string InvocationOccurrenceId,
    NativeCompanionLifecycleOperation Operation, NativeCompanionPersistence Persistence,
    NativeCompanionManifestationContinuity? ManifestationContinuity = null);

public sealed record NativeCompanionLifecycleCommand(string EventId, long ExpectedRevision,
    string CharacterId, string RelationshipId, NativeCompanionLifecycleProcedure Procedure,
    NativeCompanionRelationship? ProposedRelationship = null);

/// <summary>The existing owning backend must verify the complete snapshot and catalog,
/// earned source and procedure, current individual identity and facts, procedure-specific
/// costs, conditions, manifestation, location and other state requirements. The owner
/// commits the candidate with receipt and required existing-system effects atomically.
/// An affirmative answer is evidence, not a receipt or a resource payment.</summary>
public interface INativeCompanionLifecycleAuthority
{
    bool Authorizes(NativeCompanionRelationshipState state, NativeCompanionLifecycleCommand command,
        NativeCompanionCreatureFacts facts, IReadOnlyList<NativeCompanionEntitlement> entitlements,
        IReadOnlyList<NativeCompanionCapacityGrant> capacityGrants);
}

public sealed record NativeCompanionLifecyclePlan(string Status,
    NativeCompanionRelationshipState? State = null, string? Reason = null);

/// <summary>Bounded relationship-only candidate planning. Does not perform summoning,
/// movement, healing, resurrection, resource settlement, grant application or persistence.</summary>
public static class NativeCompanionLifecycle
{
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value);
    private static NativeCompanionLifecyclePlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeCompanionLifecyclePlan Plan(NativeCompanionRelationshipState state,
        NativeCompanionLifecycleCommand command, NativeCompanionCreatureFacts facts,
        IReadOnlyList<NativeCompanionEntitlement> entitlements,
        IReadOnlyList<NativeCompanionCapacityGrant> capacityGrants,
        INativeCompanionLifecycleAuthority authority) =>
        PlanCore(state, command, facts, entitlements, capacityGrants, authority, null, false);

    // Only the integrated receiver may submit verified independent replacement
    // facts or a staged health procedure. The public relationship-only path
    // cannot change individual identity or claim a recovery.
    internal static NativeCompanionLifecyclePlan PlanIntegrated(NativeCompanionRelationshipState state,
        NativeCompanionLifecycleCommand command, NativeCompanionCreatureFacts facts,
        IReadOnlyList<NativeCompanionEntitlement> entitlements,
        IReadOnlyList<NativeCompanionCapacityGrant> capacityGrants,
        INativeCompanionLifecycleAuthority authority, NativeCompanionCreatureFacts? replacementFacts,
        bool receiveHealth) =>
        PlanCore(state, command, facts, entitlements, capacityGrants, authority, replacementFacts, receiveHealth, true);

    private static NativeCompanionLifecyclePlan PlanCore(NativeCompanionRelationshipState state,
        NativeCompanionLifecycleCommand command, NativeCompanionCreatureFacts facts,
        IReadOnlyList<NativeCompanionEntitlement> entitlements,
        IReadOnlyList<NativeCompanionCapacityGrant> capacityGrants,
        INativeCompanionLifecycleAuthority authority, NativeCompanionCreatureFacts? replacementFacts,
        bool receiveHealth, bool integrated = false)
    {
        if (!Id(state.CharacterId) || command.CharacterId != state.CharacterId ||
            !Id(command.EventId) || !Id(command.RelationshipId) || !Id(command.Procedure.Id) ||
            !Id(command.Procedure.InvocationOccurrenceId) || !Id(facts.DefinitionId) ||
            state.Revision < 0 || state.Revision == long.MaxValue ||
            !Enum.IsDefined(command.Procedure.Operation) || !Enum.IsDefined(command.Procedure.Persistence) ||
            command.Procedure.ManifestationContinuity is { } continuity &&
                (!Enum.IsDefined(continuity) || command.Procedure.Persistence != NativeCompanionPersistence.Ephemeral ||
                 command.Procedure.Operation is not (NativeCompanionLifecycleOperation.Deploy or NativeCompanionLifecycleOperation.Withdraw or
                    NativeCompanionLifecycleOperation.Dismiss or NativeCompanionLifecycleOperation.Return)))
            return Fail("invalid-input", "Invalid relationship command scope.");
        if (command.ExpectedRevision != state.Revision)
            return Fail("stale-revision", "Relationship snapshot has changed.");
        var capacity = NativeCompanionRelationships.ResolveCapacity(state.CharacterId, capacityGrants);
        if (capacity.Status != "resolved")
            return Fail(capacity.Status, "Capacity evidence is not resolved.");
        var original = NativeCompanionRelationships.CheckCapacity(state.CharacterId, state.Maintained, [], capacity);
        if (original == "invalid-input")
            return Fail(original, "Invalid relationship snapshot.");
        if (entitlements.Any(e => e.CharacterId != state.CharacterId || !Id(e.OccurrenceId) || !Id(e.SourceId)) ||
            entitlements.Select(e => e.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != entitlements.Count)
            return Fail("invalid-input", "Invalid entitlement scope.");

        var procedure = command.Procedure;
        var invocation = entitlements.SingleOrDefault(e => e.OccurrenceId == procedure.InvocationOccurrenceId);
        if (invocation is null || invocation.ProcedureIds is null ||
            !invocation.ProcedureIds.Contains(procedure.Id, StringComparer.Ordinal))
            return Fail("unauthorized", "Procedure is not granted by this invocation.");
        var eligibility = NativeCompanionRelationships.Evaluate(invocation.Eligibility, facts);
        if (eligibility != NativeCompanionEligibilityStatus.Eligible)
            return Fail(eligibility == NativeCompanionEligibilityStatus.Unresolved ? "unresolved-eligibility" : "unauthorized",
                "Procedure invocation is not established as eligible.");

        var current = state.Maintained.SingleOrDefault(r => r.RelationshipId == command.RelationshipId);
        var proposed = state.Maintained.ToList();
        if (procedure.Operation is NativeCompanionLifecycleOperation.Acquire or NativeCompanionLifecycleOperation.Bond)
        {
            if (current is not null || command.ProposedRelationship is not { } relationship ||
                relationship.CharacterId != state.CharacterId || relationship.RelationshipId != command.RelationshipId ||
                relationship.DefinitionId != facts.DefinitionId || relationship.Persistence != procedure.Persistence ||
                (procedure.Operation == NativeCompanionLifecycleOperation.Bond &&
                 relationship.Persistence != NativeCompanionPersistence.Bonded) ||
                !relationship.InvocationOccurrenceIds.Contains(invocation.OccurrenceId, StringComparer.Ordinal) ||
                relationship.InvocationOccurrenceIds.Distinct(StringComparer.Ordinal).Count() != relationship.InvocationOccurrenceIds.Count)
                return Fail("invalid-input", "Invalid acquisition or bond identity.");
            var attached = entitlements.Where(e => relationship.InvocationOccurrenceIds.Contains(e.OccurrenceId,
                StringComparer.Ordinal)).ToArray();
            if (attached.Length != relationship.InvocationOccurrenceIds.Count ||
                attached.Any(e => NativeCompanionRelationships.Evaluate(e.Eligibility, facts) != NativeCompanionEligibilityStatus.Eligible) ||
                !NativeCompanionRelationships.HasAccess(state.CharacterId, facts, attached))
                return Fail("unauthorized", "Acquisition requires applicable access and eligible attached invocations.");
            proposed.Add(relationship);
        }
        else
        {
            if (current is null || current.DefinitionId != facts.DefinitionId || current.Persistence != procedure.Persistence ||
                !current.InvocationOccurrenceIds.Contains(invocation.OccurrenceId, StringComparer.Ordinal) ||
                current.InvocationOccurrenceIds.Distinct(StringComparer.Ordinal).Count() != current.InvocationOccurrenceIds.Count ||
                procedure.Operation != NativeCompanionLifecycleOperation.Replace && command.ProposedRelationship is not null)
                return Fail("invalid-input", "Procedure does not identify the current relationship.");
            if (procedure.Operation == NativeCompanionLifecycleOperation.Replace)
            {
                if (replacementFacts is null)
                    return Fail("integration-required", "Replacement requires independent individual state and recipient-grant settlement.");
                if (command.ProposedRelationship is not { } replacement ||
                    replacement.CharacterId != current.CharacterId || replacement.RelationshipId != current.RelationshipId ||
                    replacement.Persistence != current.Persistence || replacement.DefinitionId != replacementFacts.DefinitionId ||
                    !Id(replacement.CreatureOccurrenceId) || replacement.CreatureOccurrenceId == current.CreatureOccurrenceId ||
                    replacement.InvocationOccurrenceIds.Distinct(StringComparer.Ordinal).Count() != replacement.InvocationOccurrenceIds.Count ||
                    !current.InvocationOccurrenceIds.ToHashSet(StringComparer.Ordinal).SetEquals(replacement.InvocationOccurrenceIds))
                    return Fail("invalid-input", "Replacement must preserve the relationship and earned invocation references, not the old individual.");
                var replacementEligibility = NativeCompanionRelationships.Evaluate(invocation.Eligibility, replacementFacts);
                if (replacementEligibility != NativeCompanionEligibilityStatus.Eligible)
                    return Fail(replacementEligibility == NativeCompanionEligibilityStatus.Unresolved ? "unresolved-eligibility" : "unauthorized",
                        "The replacement is not established as eligible for the procedure.");
                var attached = entitlements.Where(e => replacement.InvocationOccurrenceIds.Contains(e.OccurrenceId, StringComparer.Ordinal)).ToArray();
                if (!NativeCompanionRelationships.HasAccess(state.CharacterId, replacementFacts, attached))
                    return Fail("unauthorized", "The replacement requires at least one applicable access entitlement.");
                // Peer invocations may become inapplicable; retain the earned
                // references and let the recipient binder reevaluate them.
                proposed[proposed.IndexOf(current)] = replacement;
            }
            else if (procedure.Operation is NativeCompanionLifecycleOperation.Recover or NativeCompanionLifecycleOperation.Restore)
            {
                if (!receiveHealth)
                    return Fail("integration-required", "Procedure requires existing health settlement.");
                // Same relationship and individual; only the separate health
                // owner's explicitly authorized operation may change health.
            }
            else
            {
                // A manifestation may explicitly retain the same individual. Only
                // the integrated owner-receiving path may accept these terms; the
                // owner verifies the authored continuity and all manifestation
                // effects. The relationship alone never restores health or resources.
                if (current.Persistence == NativeCompanionPersistence.Ephemeral &&
                    procedure.Operation is NativeCompanionLifecycleOperation.Deploy or NativeCompanionLifecycleOperation.Withdraw or
                        NativeCompanionLifecycleOperation.Dismiss or NativeCompanionLifecycleOperation.Return &&
                    (!integrated || procedure.ManifestationContinuity != NativeCompanionManifestationContinuity.RetainIndividual))
                    return Fail("unresolved-lifecycle", "Ephemeral continuity requires an authored integrated procedure.");
                NativeCompanionDeployment? next = (procedure.Operation, current.Deployment) switch
                {
                    (NativeCompanionLifecycleOperation.Deploy, NativeCompanionDeployment.Withdrawn) => NativeCompanionDeployment.Deployed,
                    (NativeCompanionLifecycleOperation.Withdraw, NativeCompanionDeployment.Deployed) => NativeCompanionDeployment.Withdrawn,
                    (NativeCompanionLifecycleOperation.Dismiss, NativeCompanionDeployment.Deployed) => NativeCompanionDeployment.Dismissed,
                    (NativeCompanionLifecycleOperation.Return, NativeCompanionDeployment.Dismissed) => NativeCompanionDeployment.Deployed,
                    _ => null
                };
                if (procedure.Operation == NativeCompanionLifecycleOperation.Release)
                    proposed.Remove(current);
                else if (next is { } deployment)
                    proposed[proposed.IndexOf(current)] = current with { Deployment = deployment };
                else return Fail("invalid-transition", "No supported relationship transition for this procedure and state.");
            }
        }

        var status = NativeCompanionRelationships.CheckCapacity(state.CharacterId, proposed, [], capacity);
        if (status != "resolved") return Fail(status, "Proposed relationship set violates capacity or identity.");
        if (!authority.Authorizes(state, command, facts, entitlements, capacityGrants))
            return Fail("unauthorized", "Owner evidence did not authorize the procedure.");
        return new("resolved", state with { Revision = state.Revision + 1, Maintained = proposed.ToArray() });
    }
}

public sealed record NativeCompanionInvocationAttachmentCommand(string EventId, long ExpectedRevision,
    string CharacterId, string RelationshipId, IReadOnlyList<string> InvocationOccurrenceIds);

/// <summary>Verify the exact earned occurrences, recipient selection, catalog and
/// current owner state. This attaches relationship references only; the existing
/// feature-grant system owns all acquisition and mechanical application.</summary>
public interface INativeCompanionInvocationAttachmentAuthority
{
    bool Authorizes(NativeCompanionRelationshipState state,
        NativeCompanionInvocationAttachmentCommand command, NativeCompanionCreatureFacts facts,
        IReadOnlyList<NativeCompanionEntitlement> entitlements,
        IReadOnlyList<NativeCompanionCapacityGrant> capacityGrants);
}

public static class NativeCompanionInvocationAttachment
{
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value);

    public static NativeCompanionLifecyclePlan Plan(NativeCompanionRelationshipState state,
        NativeCompanionInvocationAttachmentCommand command, NativeCompanionCreatureFacts facts,
        IReadOnlyList<NativeCompanionEntitlement> entitlements,
        IReadOnlyList<NativeCompanionCapacityGrant> capacityGrants,
        INativeCompanionInvocationAttachmentAuthority authority)
    {
        NativeCompanionLifecyclePlan Fail(string status, string reason) => new(status, Reason: reason);
        if (!Id(state.CharacterId) || command.CharacterId != state.CharacterId ||
            !Id(command.EventId) || !Id(command.RelationshipId) || !Id(facts.DefinitionId) ||
            state.Revision < 0 || state.Revision == long.MaxValue ||
            command.InvocationOccurrenceIds.Count == 0 ||
            command.InvocationOccurrenceIds.Any(id => !Id(id)) ||
            command.InvocationOccurrenceIds.Distinct(StringComparer.Ordinal).Count() != command.InvocationOccurrenceIds.Count ||
            entitlements.Any(e => e.CharacterId != state.CharacterId || !Id(e.OccurrenceId) || !Id(e.SourceId)) ||
            entitlements.Select(e => e.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != entitlements.Count)
            return Fail("invalid-input", "Invalid attachment scope.");
        if (command.ExpectedRevision != state.Revision)
            return Fail("stale-revision", "Relationship snapshot has changed.");
        var capacity = NativeCompanionRelationships.ResolveCapacity(state.CharacterId, capacityGrants);
        var status = NativeCompanionRelationships.CheckCapacity(state.CharacterId, state.Maintained, [], capacity);
        if (status != "resolved") return Fail(status, "Current relationship capacity is not resolved.");
        var current = state.Maintained.SingleOrDefault(r => r.RelationshipId == command.RelationshipId);
        if (current is null || current.DefinitionId != facts.DefinitionId ||
            current.InvocationOccurrenceIds.Distinct(StringComparer.Ordinal).Count() != current.InvocationOccurrenceIds.Count ||
            command.InvocationOccurrenceIds.Any(id => current.InvocationOccurrenceIds.Contains(id, StringComparer.Ordinal)))
            return Fail("invalid-input", "Attachment must identify a current relationship and new occurrences.");
        var additions = entitlements.Where(e => command.InvocationOccurrenceIds.Contains(e.OccurrenceId,
            StringComparer.Ordinal)).ToArray();
        if (additions.Length != command.InvocationOccurrenceIds.Count)
            return Fail("unauthorized", "Attachment lacks an earned invocation.");
        foreach (var addition in additions)
        {
            var eligibility = NativeCompanionRelationships.Evaluate(addition.Eligibility, facts);
            if (eligibility != NativeCompanionEligibilityStatus.Eligible)
                return Fail(eligibility == NativeCompanionEligibilityStatus.Unresolved ? "unresolved-eligibility" : "unauthorized",
                    "New invocation is not established as eligible.");
        }
        var ids = current.InvocationOccurrenceIds.Concat(command.InvocationOccurrenceIds)
            .OrderBy(id => id, StringComparer.Ordinal).ToArray();
        var attached = entitlements.Where(e => ids.Contains(e.OccurrenceId, StringComparer.Ordinal)).ToArray();
        if (!NativeCompanionRelationships.HasAccess(state.CharacterId, facts, attached))
            return Fail("unauthorized", "No applicable access entitlement.");
        if (!authority.Authorizes(state, command, facts, entitlements, capacityGrants))
            return Fail("unauthorized", "Owner did not authorize attachment.");
        // Previously attached but currently inapplicable occurrences are retained as
        // references; current applicability is evaluated independently on every use.
        var next = current with { InvocationOccurrenceIds = ids };
        return new("resolved", state with { Revision = state.Revision + 1,
            Maintained = state.Maintained.Select(r => r.RelationshipId == next.RelationshipId ? next : r).ToArray() });
    }
}
