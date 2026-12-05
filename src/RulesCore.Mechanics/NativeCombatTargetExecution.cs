using RulesCore.Content;

namespace RulesCore.Mechanics;

// These are verified runtime identity projections, not per-statblock schema
// decisions, roster persistence or automatic classification of legacy imports.
public sealed record NativeCombatantBinding(string CombatantId, string ModelId, string SizeId);
public enum NativeCombatTargetKind { Creature, Component }
public enum NativeCombatDamageReceiverKind { OrdinaryHealth, SourceSpecific }

// A component is an actual target of an existing participant, not another
// initiative entry. The receiving owner and its procedure are explicit.
public sealed record NativeCombatTargetBinding(string TargetId, string CombatantId,
    NativeCombatTargetKind Kind, NativeCombatDamageReceiverKind ReceiverKind,
    string ReceiverOwnerId, long ExpectedReceiverRevision, string? ProcedureId = null);

public sealed record NativeCombatTargetContext(string RulesetId, string Fingerprint, string EncounterId,
    string MappingOwnerId, long ExpectedMappingRevision, NativeCombatantBinding Actor,
    NativeCombatantBinding TargetCombatant, NativeCombatTargetBinding Target);

// Separate from a health command: no fabricated ordinary health snapshot.
public sealed record NativeCombatSpecializedDamageRequest(string EventId, string SourceId,
    string TargetId, NativeCombatDamageRequest Damage, NativeCombatEventCommand Checkpoint,
    NativeVerifiedCombatAttackRequest? Attack = null);

// A verified handoff is NOT a committed receipt, a state replacement,
// a universal vitality rule or permission to advance the event. The actual
// authored procedure must receive it (including any condition, behavior,
// component and defeat consequences) with the original transaction.
public sealed record NativeCombatSpecializedDamageHandoff(NativeCombatTargetContext Context,
    string EventId, string SourceId, string ActivityId, string CheckpointId,
    long ExpectedEventRevision, NativeCombatDamageResult Mitigation,
    NativeVerifiedCombatAttackRequest? Attack, NativeVerifiedCombatAttackResult? AttackResult,
    IReadOnlyList<NativeCombatExecutionRevision> ReadDependencies);

public sealed record NativeCombatTargetExecutionPlan(string Status,
    NativeCombatHealthExecutionPlan? Ordinary = null,
    NativeCombatSpecializedDamageHandoff? Specialized = null, string? Reason = null);

public interface INativeCombatTargetMappingAuthority
{
    // Verify actual participant identity and classification, encounter and
    // exact target mapping, effective geometry/anatomy and scoped size,
    // current mapping revision, live receiver/entitlement and complete
    // source-specific prerequisites. Classification alone supplies no grant.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatTargetContext context,
        NativeCombatActivityState actor, NativeCombatActivityState target,
        long mappingRevision, NativeCombatEventState events);
}

public interface INativeCombatTargetExecutionAuthority : INativeCombatHealthExecutionAuthority,
    INativeCombatTargetMappingAuthority
{
    // Verify exact ordinary health applicability, including absence of
    // applicable exceptional vitality, behavior, special defeat or other
    // consequences that this transaction cannot receive.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatTargetContext context,
        NativeCombatHealthExecutionState state, NativeCombatHealthExecutionRequest request,
        NativeCombatHealthExecutionPlan candidate);

    // Verify exact source and authorized damage grouping/mitigation, actual
    // current specialized target/receiver revision, complete applicable
    // consequences and non-replay. No receiver may redirect to ordinary HP
    // or invent a procedure. This predicate does not apply damage.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatTargetContext context,
        NativeCombatActivityState actor, NativeCombatActivityState target,
        NativeCombatEventState events, long receiverRevision, NativeCombatSpecializedDamageRequest request);
}

public static class NativeCombatTargetExecution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeCombatTargetExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
    private static bool Valid(NativeCombatantBinding? b) =>
        b is not null && Id(b.CombatantId) &&
        b.ModelId is "combatant-model.standard" or "combatant-model.complex" &&
        NativeCombatSize.Index(b.SizeId) is not null;

    internal static string? Validate(NativeCatalogSnapshot catalog, NativeCombatTargetContext context,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeCombatEventState events,
        long mappingRevision, INativeCombatTargetMappingAuthority authority)
    {
        if (context.RulesetId != catalog.RulesetId || context.Fingerprint != catalog.Fingerprint)
            return "ruleset-version-mismatch";
        if (!Id(context.EncounterId) || !Id(context.MappingOwnerId) ||
            mappingRevision is < 0 or long.MaxValue || !Valid(context.Actor) || !Valid(context.TargetCombatant) ||
            context.Target is not { } binding || !Id(binding.TargetId) || !Id(binding.ReceiverOwnerId) ||
            binding.ExpectedReceiverRevision is < 0 or long.MaxValue ||
            !Enum.IsDefined(binding.Kind) || !Enum.IsDefined(binding.ReceiverKind) ||
            binding.CombatantId != context.TargetCombatant.CombatantId ||
            (binding.Kind == NativeCombatTargetKind.Creature
                ? binding.TargetId != binding.CombatantId
                : binding.TargetId == binding.CombatantId ||
                    binding.ReceiverKind != NativeCombatDamageReceiverKind.SourceSpecific) ||
            (binding.ReceiverKind == NativeCombatDamageReceiverKind.OrdinaryHealth
                ? binding.ProcedureId is not null : !Id(binding.ProcedureId)) ||
            !NativeCombatActivityResolution.Valid(actor) || !NativeCombatActivityResolution.Valid(target) ||
            actor.EncounterId != context.EncounterId || target.EncounterId != context.EncounterId ||
            events.EncounterId != context.EncounterId ||
            actor.ActorId != context.Actor.CombatantId || target.ActorId != context.TargetCombatant.CombatantId ||
            actor.Budget.PolicyId != target.Budget.PolicyId ||
            actor.ActorId == target.ActorId && (actor != target || context.Actor != context.TargetCombatant))
            return "invalid-input";
        if (mappingRevision != context.ExpectedMappingRevision)
            return "stale-revision";
        return authority.Authorizes(catalog, context, actor, target, mappingRevision, events)
            ? null : "unauthorized";
    }

    // Both models use the exact same ordinary health, condition, relationship,
    // magic and event pipeline. The mapping remains a read dependency.
    public static NativeCombatTargetExecutionPlan PlanOrdinary(NativeCatalogSnapshot catalog,
        NativeCombatTargetContext context, long mappingRevision, NativeCombatHealthExecutionState state,
        NativeCombatHealthExecutionRequest request, INativeCombatTargetExecutionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        if (state is not { Health: { } health, Events: { } events, Activities: { } activities } ||
            context.Actor is null || context.TargetCombatant is null ||
            activities.Any(x => x is null) ||
            activities.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            activities.SingleOrDefault(x => x.ActorId == context.Actor.CombatantId) is not { } actor ||
            activities.SingleOrDefault(x => x.ActorId == context.TargetCombatant.CombatantId) is not { } target)
            return Fail("invalid-input", "Actual participant snapshots required in the shared encounter.");
        var validation = Validate(catalog, context, actor, target, events, mappingRevision, authority);
        if (validation is not null)
            return Fail(validation, "Exact current combatant and target mapping required.");
        if (context.Target.ReceiverKind != NativeCombatDamageReceiverKind.OrdinaryHealth)
            return Fail("receiver-required", "The actual target requires its explicit source-specific receiver.");
        if (health.OwnerId != context.Target.ReceiverOwnerId ||
            (request.Damage?.Damage.TargetId ?? request.Recovery?.TargetId) != context.Target.TargetId ||
            events.Stack?.LastOrDefault()?.Opening.ActorId != actor.ActorId)
            return Fail("invalid-input", "Health, actor and operation must match the exact bound target.");
        if (health.Revision != context.Target.ExpectedReceiverRevision)
            return Fail("stale-revision", "Current health receiver changed.");
        var candidate = NativeCombatHealthExecution.Plan(catalog, state, request, authority);
        if (candidate.Status != "ready-for-owner-commit" || candidate.Envelope is not { } envelope)
            return Fail(candidate.Status, candidate.Reason ?? "Ordinary health execution rejected.");
        var next = candidate with { Envelope = envelope with { Revisions =
            Array.AsReadOnly(envelope.Revisions.Append(new NativeCombatExecutionRevision(
                "target-mapping", context.MappingOwnerId, mappingRevision, mappingRevision)).ToArray()) } };
        return authority.CanReceiveAtomically(catalog, context, state, request, next)
            ? new("ready-for-owner-commit", next)
            : Fail("owner-transaction-unavailable", "Exact target routing and all consequences require atomic receiving.");
    }

    // First specialized handoff supports ordinary hit or other verified
    // damage only. No generic component/alternative HP arithmetic, automatic
    // critical formula, phase ordering, defeat or spillover.
    public static NativeCombatTargetExecutionPlan PrepareSpecializedDamage(NativeCatalogSnapshot catalog,
        NativeCombatTargetContext context, long mappingRevision, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, long receiverRevision,
        NativeCombatSpecializedDamageRequest request, INativeCombatTargetExecutionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var validation = Validate(catalog, context, actor, target, events, mappingRevision, authority);
        if (validation is not null)
            return Fail(validation, "Exact current combatant and target mapping required.");
        if (context.Target.ReceiverKind != NativeCombatDamageReceiverKind.SourceSpecific)
            return Fail("invalid-input", "Ordinary health requires the ordinary health execution path.");
        if (receiverRevision != context.Target.ExpectedReceiverRevision)
            return Fail("stale-revision", "Current source-specific receiver changed.");
        var r = request;
        if (!Id(r.EventId) || !Id(r.SourceId) || r.TargetId != context.Target.TargetId ||
            r.Damage is not { } damage || damage.CurrentHitPoints is not null || damage.MaximumHitPoints is not null ||
            r.Checkpoint is not { } checkpoint || checkpoint.EncounterId != context.EncounterId ||
            checkpoint.Operation != NativeCombatEventOperation.Provisional &&
                !(checkpoint.Operation == NativeCombatEventOperation.Resolve && checkpoint.Outcome == NativeCombatEventOutcome.Completed) ||
            !Id(checkpoint.ActivityId) || !Id(checkpoint.CommandId) || !Id(checkpoint.EvidenceId) ||
            new[] { r.EventId, checkpoint.ActivityId, checkpoint.CommandId }.Distinct(StringComparer.Ordinal).Count() != 3 ||
            r.Attack is { } a && (a.EventId != checkpoint.ActivityId || a.AttackerId != actor.ActorId ||
                a.DefenderId != r.TargetId || a.EncounterId != context.EncounterId || a.SourceId != r.SourceId))
            return Fail("invalid-input", "Exact actual specialized target, grouped damage and distinct checkpoint required.");
        if (damage.RulesetId != catalog.RulesetId || damage.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (checkpoint.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Current event checkpoint changed.");
        if (events.Stack?.LastOrDefault() is not { } frame ||
            frame.Opening.ActivityId != checkpoint.ActivityId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != r.SourceId || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact unresolved source event required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted source eligibility first.");
        if (!authority.Authorizes(catalog, context, actor, target, events, receiverRevision, r))
            return Fail("unauthorized", "Actual specialized damage, receiver and consequences not verified.");
        NativeVerifiedCombatAttackResult? rolled = null;
        if (r.Attack is { } attack)
        {
            rolled = NativeVerifiedCombatAttack.Resolve(catalog, attack, authority);
            if (rolled.Status != "resolved" || rolled.Attack?.Hit is not bool hit)
                return Fail(rolled.Status, rolled.Reason ?? "Specialized attack requires ordinary settled hit evidence.");
            if (!hit)
                return Fail("miss", "An ordinary miss does not authorize specialized damage.");
        }
        var mitigation = NativeCombatDamageResolver.Resolve(damage);
        if (mitigation.Status != "resolved" || mitigation.FinalDamage is null)
            return Fail(mitigation.Status, mitigation.Reason ?? "Specialized damage arithmetic unresolved.");
        var reads = new List<NativeCombatExecutionRevision> {
            new("target-mapping", context.MappingOwnerId, mappingRevision, mappingRevision),
            new("activity", actor.ActorId, actor.Revision, actor.Revision),
            new("events", events.EncounterId, events.Revision, events.Revision),
            new("specialized-receiver", context.Target.ReceiverOwnerId, receiverRevision, receiverRevision)
        };
        if (actor.ActorId != target.ActorId)
            reads.Add(new("activity", target.ActorId, target.Revision, target.Revision));
        var handoff = new NativeCombatSpecializedDamageHandoff(context, r.EventId, r.SourceId,
            checkpoint.ActivityId, checkpoint.CommandId, events.Revision, mitigation, r.Attack, rolled,
            Array.AsReadOnly(reads.ToArray()));
        return new("receiver-required", Specialized: handoff,
            Reason: "Explicit authored receiver must settle damage and all consequences before event commitment.");
    }
}
