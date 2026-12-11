using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Source-neutral, already authorized save-for-half damage parameters.
/// Not an action, grant, spellcast, resource, targeting or acquisition record.</summary>
public sealed record NativeSaveDamageProfile(string SaveId, int Dc, string DamageTypeId,
    int DiceCount, int DieFaces);

internal static class NativeSaveDamageReceiving
{
    // The spell path uses the same nonnegative integer rounding, without
    // requiring a nonspell delivery to manufacture any spellcasting facts.
    internal static long Half(long amount) => amount / 2;

    internal static bool Valid(NativeSaveDamageProfile p) =>
        p is not null && p.SaveId is "strength" or "dexterity" or "constitution" or
            "intelligence" or "wisdom" or "charisma" or "fortitude" or "reflex" or "will" &&
        p.Dc is >= 0 and <= 1000000 && NativeCreatureAdvancement.Id(p.DamageTypeId) &&
        p.DiceCount is >= 1 and <= 1000 && p.DieFaces is >= 2 and <= 1000;

    /// <summary>Called only by a verified source-specific delivery owner.
    /// Verify actual ordinary save, exact typed pre-mitigation damage and
    /// target child event, then use the existing ordinary target/health
    /// execution. The caller must receive the full final read/receipt set
    /// together with its own historical activation and target membership.</summary>
    internal static NativeCombatTargetExecutionPlan Plan(NativeCatalogSnapshot catalog,
        NativeSaveDamageProfile profile, string paidActivityId, string sourceId,
        NativeCombatTargetContext mapping, long mappingRevision,
        NativeCombatHealthExecutionState state, NativeVerifiedSavingThrowRequest save,
        IReadOnlyList<int> rolls, NativeCombatHealthExecutionRequest request,
        INativeCombatTargetExecutionAuthority authority,
        IReadOnlyList<NativeCombatExecutionRevision> sourceReads)
    {
        NativeCombatTargetExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (!Valid(profile) || !NativeCreatureAdvancement.Id(paidActivityId) ||
            !NativeCreatureAdvancement.Id(sourceId) ||
            mapping?.Target is not { Kind: NativeCombatTargetKind.Creature } target ||
            mapping.Actor is null || mapping.TargetCombatant is null ||
            sourceReads is not { Count: > 0 and <= 100 } ||
            sourceReads.Any(r => r is null || !NativeCreatureAdvancement.Id(r.Domain) ||
                !NativeCreatureAdvancement.Id(r.OwnerId) || r.ExpectedRevision < 0 ||
                r.CandidateRevision != r.ExpectedRevision) ||
            sourceReads.Select(r => (r.Domain, r.OwnerId)).Distinct().Count() != sourceReads.Count ||
            state?.Events?.Stack is not { Count: >= 2 } stack ||
            stack[^2] is not { Phase: NativeCombatEventPhase.During, NeedsReevaluation: false } parent ||
            stack[^1] is not { Phase: NativeCombatEventPhase.During, NeedsReevaluation: false } child ||
            parent.Opening.ActivityId != paidActivityId || parent.Opening.SourceId != sourceId ||
            parent.Opening.ActorId != mapping.Actor.CombatantId ||
            child.Opening.ParentId != paidActivityId || child.Opening.SourceId != sourceId ||
            child.Opening.ActorId != parent.Opening.ActorId || child.Opening.Kind != NativeCombatEventKind.Activity ||
            request?.Checkpoint is not { Operation: NativeCombatEventOperation.Resolve,
                Outcome: NativeCombatEventOutcome.Completed } cp ||
            cp.ActivityId != child.Opening.ActivityId ||
            request.Damage?.Damage is not { Origin: NativeDamageOriginKind.Other } dr ||
            request.Recovery is not null || request.CoupDeGrace is not null ||
            dr.EventId != cp.ActivityId || dr.SourceId != sourceId || dr.TargetId != target.TargetId ||
            dr.EncounterId != mapping.EncounterId || dr.DamageGroups is not { Count: 1 } groups ||
            groups[0] is not { } group || group.DamageTypeId != profile.DamageTypeId ||
            group.Contributions is not { Count: 1 } contributions ||
            dr.Attack is not null || dr.AttackDisposition is not null || dr.AutomaticCriticalGrant is not null ||
            save is null || save.EncounterId != mapping.EncounterId || save.ActorId != target.TargetId ||
            save.SourceId != sourceId || save.SaveId != profile.SaveId || save.Dc != profile.Dc ||
            save.EventId == cp.CommandId || save.EventId == cp.EvidenceId ||
            !NativeCombatEventResolution.FreshCheckpointReceipts(state.Events, save.EventId) ||
            rolls is null || rolls.Count != profile.DiceCount || rolls.Any(d => d < 1 || d > profile.DieFaces))
            return Fail("invalid-input", "Exact paid source, target child, verified save and authored damage dice required.");
        var actual = NativeVerifiedSavingThrow.Resolve(catalog, save, authority);
        if (actual.Status != "resolved" || actual.Succeeded is not bool succeeded)
            return Fail(actual.Status, actual.Reason ?? "Ordinary save is unresolved.");
        int amount = (int)(succeeded ? Half(rolls.Sum(x => (long)x)) : rolls.Sum(x => (long)x));
        if (amount != dr.IncomingDamage || amount != contributions[0])
            return Fail("invalid-input", "Typed damage must equal the actual save-adjusted roll, before mitigation.");
        var result = NativeCombatTargetExecution.PlanOrdinary(catalog, mapping, mappingRevision, state, request, authority);
        if (result.Status != "ready-for-owner-commit" || result.Ordinary is not { Envelope: { } envelope } ordinary)
            return result;
        if (envelope.NewReceiptIds.Contains(save.EventId, StringComparer.Ordinal) ||
            state.Magic.Receipts.Any(x => x.EventId == save.EventId))
            return Fail("duplicate-event", "The actual save receipt must be new and distinct from all consequences.");
        var revisions = envelope.Revisions.ToList();
        foreach (var read in sourceReads)
        {
            var existing = revisions.SingleOrDefault(v => v.Domain == read.Domain && v.OwnerId == read.OwnerId);
            if (existing is not null && existing.ExpectedRevision != read.ExpectedRevision)
                return Fail("stale-revision", "Save or source dependency conflicts with ordinary receiving.");
            if (existing is null) revisions.Add(read);
        }
        var complete = ordinary with { Envelope = envelope with
        {
            NewReceiptIds = Array.AsReadOnly(envelope.NewReceiptIds.Append(save.EventId).ToArray()),
            Revisions = Array.AsReadOnly(revisions.ToArray())
        }};
        return authority.CanReceiveAtomically(catalog, mapping, state, request, complete)
            ? result with { Ordinary = complete }
            : Fail("owner-transaction-unavailable", "Actual save and all target consequences require one atomic receipt.");
    }
}
