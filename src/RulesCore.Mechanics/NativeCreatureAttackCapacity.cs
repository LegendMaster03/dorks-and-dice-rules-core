namespace RulesCore.Mechanics;

/// <summary>One authored progression entitlement for the ordinary Attack
/// Action. A noncumulative count is total capacity; a cumulative count is
/// additional capacity. This does not declare a creature Multiattack action,
/// a particular natural attack, another action or additional payment.</summary>
internal sealed record NativeCreatureAttackCapacityContribution(string Id, int Count, bool Cumulative = false);

/// <summary>Trusted current mapped creature projection and its complete
/// dependency reads. The existing activity owner verifies actual scope,
/// current catalog, source applicability, actor mapping and all other grants.
/// Never accepted from an activity command or a public caller's state.</summary>
public sealed record NativeCreatureAttackCapacityBasis(string ActorId,
    NativeEffectiveCreatureProjection Creature, long CreatureStateRevision,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);

public interface INativeCreatureAttackCapacityActivityAuthority : INativeCombatActivityAuthority
{
    // Determine from the actual actor, not from presence of submitted grants.
    bool RequiresCreatureAttackCapacity(NativeCombatActivityState state, NativeCombatActivityCommand command);
    NativeCreatureAttackCapacityBasis? LoadCreatureAttackCapacity(NativeCombatActivityState state, NativeCombatActivityCommand command);
}

public interface INativeCreatureAttackCapacityCommitmentAuthority : INativeCreatureAttackCapacityActivityAuthority
{
    // Existing activity/event transaction rechecks every projected read,
    // including actual acquisition, roster and external progression reads,
    // and receives activity, checkpoint, costs and receipts together.
    bool CanReceiveCreatureAttackCapacityAtomically(NativeCombatActivityState activity, NativeCombatEventState events,
        NativeCombatActivityCommand command, NativeCombatEventCommand checkpoint, NativeCombatCommitmentPlan candidate);
}

internal sealed record NativeCreatureAttackCapacityEvidenceResult(string Status,
    IReadOnlyList<NativeCombatExecutionRevision>? Revisions = null, string? Reason = null);

internal static class NativeCreatureAttackCapacity
{
    internal const string GrantPrefix = "creature-attack-capacity:";
    internal static bool Valid(IReadOnlyList<NativeCreatureAttackCapacityContribution>? grants) =>
        grants is null || grants.Count is > 0 and <= 100 && grants.All(g => g is not null &&
            NativeCreatureAdvancement.Id(g.Id) && g.Count is >= 1 and <= 1000000) &&
        grants.Select(g => g.Id).Distinct(StringComparer.Ordinal).Count() == grants.Count;

    private static bool IsNative(NativeCombatAttackCapacityGrant? g) =>
        g?.OccurrenceId?.StartsWith(GrantPrefix, StringComparison.Ordinal) == true;

    internal static bool Matches(IReadOnlyList<NativeCombatAttackCapacityGrant> expected,
        IReadOnlyList<NativeCombatAttackCapacityGrant>? supplied)
    {
        var actual = (supplied ?? []).Where(IsNative).ToArray();
        return expected.All(IsNative) && actual.Length == expected.Count && actual.ToHashSet().SetEquals(expected);
    }

    internal static NativeCreatureAttackCapacityEvidenceResult Receive(NativeCombatActivityState state,
        NativeCombatActivityCommand command, INativeCombatActivityAuthority authority)
    {
        if (command.Kind != NativeCombatActivityKind.BeginAttackAction) return new("resolved");
        var owner = authority as INativeCreatureAttackCapacityActivityAuthority;
        var supplied = command.AttackCapacityGrants ?? [];
        var required = owner?.RequiresCreatureAttackCapacity(state, command) == true;
        var actual = supplied.Where(IsNative).ToArray();
        if (!required)
            return actual.Length == 0 ? new("resolved") :
                new("unauthorized", Reason: "Creature advancement attack grants require their actual current owner.");
        if (owner?.LoadCreatureAttackCapacity(state, command) is not
            { Creature: { Status: "partial", AdvancementAttackCapacity: { } expected } creature } basis ||
            basis.ActorId != state.ActorId || basis.CreatureStateRevision < 0 ||
            !NativeCreatureAdvancement.Id(creature.OccurrenceId) ||
            NativeCombatActivityResolution.ResolveAttackCapacity(expected).Status != "resolved" ||
            !Matches(expected, supplied) ||
            basis.ReadRevisions is not { Count: > 0 and <= 1000 } reads ||
            reads.Any(r => r is null || !NativeCreatureAdvancement.Id(r.Domain) || !NativeCreatureAdvancement.Id(r.OwnerId) ||
                r.ExpectedRevision < 0 || r.ExpectedRevision != r.CandidateRevision) ||
            reads.Select(r => (r.Domain, r.OwnerId)).Distinct().Count() != reads.Count ||
            !reads.Any(r => r.Domain == "creature-state" && r.OwnerId == creature.OccurrenceId &&
                r.ExpectedRevision == basis.CreatureStateRevision))
            return new("creature-attack-capacity-unresolved", Reason: "Exact current mapped creature, complete advancement grants and read dependencies required.");
        // Ordinary authorization verifies every non-advancement grant.
        // The existing resolver determines total capacity, not this adapter.
        return new("resolved", Array.AsReadOnly(reads.ToArray()));
    }
}
