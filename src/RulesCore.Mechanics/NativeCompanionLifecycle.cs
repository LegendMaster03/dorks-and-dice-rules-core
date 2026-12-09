namespace RulesCore.Mechanics;

public enum NativeCompanionLifecycleOperation
{
    Acquire, Bond, Deploy, Withdraw, Dismiss, Return, Recover, Restore, Replace, Release
}

/// <summary>Owner-loaded relationship snapshot, not a second persistence authority.
/// Individual state is referenced by CreatureOccurrenceId and is not owned here.</summary>
public sealed record NativeCompanionRelationshipState(string CharacterId, long Revision,
    IReadOnlyList<NativeCompanionRelationship> Maintained);

public sealed record NativeCompanionLifecycleProcedure(string Id, string InvocationOccurrenceId,
    NativeCompanionLifecycleOperation Operation, NativeCompanionPersistence Persistence);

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
        INativeCompanionLifecycleAuthority authority)
    {
        if (!Id(state.CharacterId) || command.CharacterId != state.CharacterId ||
            !Id(command.EventId) || !Id(command.RelationshipId) || !Id(command.Procedure.Id) ||
            !Id(command.Procedure.InvocationOccurrenceId) || !Id(facts.DefinitionId) ||
            state.Revision < 0 || state.Revision == long.MaxValue ||
            !Enum.IsDefined(command.Procedure.Operation) || !Enum.IsDefined(command.Procedure.Persistence))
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
            if (command.ProposedRelationship is not null || current is null ||
                current.DefinitionId != facts.DefinitionId || current.Persistence != procedure.Persistence ||
                !current.InvocationOccurrenceIds.Contains(invocation.OccurrenceId, StringComparer.Ordinal))
                return Fail("invalid-input", "Procedure does not identify the current relationship.");
            // Recovery/restoration require the health owner; replacement requires earned
            // grant rebinding and new individual state. Do not fabricate those effects.
            if (procedure.Operation is NativeCompanionLifecycleOperation.Recover or
                NativeCompanionLifecycleOperation.Restore or NativeCompanionLifecycleOperation.Replace)
                return Fail("integration-required", "Procedure requires existing health or recipient-grant settlement.");
            // Ephemeral end-of-manifestation and loss-of-entitlement handling are not
            // universally equivalent to dismissal, withdrawal or release.
            if (current.Persistence == NativeCompanionPersistence.Ephemeral &&
                procedure.Operation is NativeCompanionLifecycleOperation.Withdraw or
                    NativeCompanionLifecycleOperation.Dismiss or NativeCompanionLifecycleOperation.Return)
                return Fail("unresolved-lifecycle", "Ephemeral continuity requires an authored procedure.");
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

        var status = NativeCompanionRelationships.CheckCapacity(state.CharacterId, proposed, [], capacity);
        if (status != "resolved") return Fail(status, "Proposed relationship set violates capacity or identity.");
        if (!authority.Authorizes(state, command, facts, entitlements, capacityGrants))
            return Fail("unauthorized", "Owner evidence did not authorize the procedure.");
        return new("resolved", state with { Revision = state.Revision + 1, Maintained = proposed.ToArray() });
    }
}
