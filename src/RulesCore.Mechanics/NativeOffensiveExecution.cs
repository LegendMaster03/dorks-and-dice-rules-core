using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeOffensiveCommitmentExecutionRequest(string RulesetId, string Fingerprint,
    NativeCombatActivityCommand Commitment, NativeCombatEventCommand Checkpoint);

public sealed record NativeOffensiveCommitmentExecutionPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeCombatActivityState? Activity = null,
    NativeCombatEventState? Events = null, NativeOffensiveAttackGrant? Grant = null, string? Reason = null);

public sealed record NativeOffensiveHitExecutionRequest(NativeCombatTargetContext Target,
    long ExpectedMappingRevision, long ExpectedActorRevision, NativeOffensiveAttackGrant Grant,
    string RollReceiptId, NativeCombatHealthExecutionRequest Health);

public sealed record NativeOffensiveHitExecutionPlan(string Status,
    NativeCombatHealthExecutionPlan? Health = null, NativeOffensiveAttackGrant? ConsumedGrant = null,
    string? Reason = null);

public interface INativeOffensiveExecutionAuthority : INativeCombatTargetExecutionAuthority
{
    // Verify actual procedure entitlement, current geometry/source eligibility,
    // exact declaration/constituent, payment and receipt non-replay. Charge
    // approach is received by the shared movement path, not here.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeOffensiveCommitmentExecutionRequest request);
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeOffensiveCommitmentExecutionRequest request,
        NativeOffensiveCommitmentExecutionPlan candidate);

    // Verify exact issued and unconsumed constituent, historical committed
    // actual roll (including timed grants), current target/source and all
    // consequences. Commit grant consumption with the mapped outcome; no
    // new Action, attack slot or roll. A claimed grant alone is not authority.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
        NativeOffensiveHitExecutionRequest request);
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
        NativeOffensiveHitExecutionRequest request, NativeOffensiveHitExecutionPlan candidate);
}

public static class NativeOffensiveExecution
{
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;

    public static NativeOffensiveCommitmentExecutionPlan Commit(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatEventState events,
        NativeOffensiveCommitmentExecutionRequest request, INativeOffensiveExecutionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeOffensiveCommitmentExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (r.RulesetId != catalog.RulesetId || r.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (!NativeCombatActivityResolution.Valid(actor) || r.Commitment is not { } pay ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Provisional, EvidenceId: { } evidence } cp ||
            !Id(pay.EventId) || !Id(pay.SourceId) || !Id(cp.CommandId) || !Id(evidence) ||
            new[] { pay.EventId, cp.CommandId, evidence }.Distinct(StringComparer.Ordinal).Count() != 3 ||
            (pay.Kind == NativeCombatActivityKind.FullTurnAction
                ? pay.Payment != NativeCombatPayment.PrimaryAction || pay.OffensiveDeclaration is null
                : pay.Kind != NativeCombatActivityKind.IndividualAttack || pay.Payment != NativeCombatPayment.None ||
                    !Id(pay.OffensiveProcedureId) || !Id(pay.OffensiveTargetId)))
            return Fail("invalid-input", "Exact offensive Full-Turn declaration or unpaid constituent commitment required.");
        if (actor.Revision != pay.ExpectedRevision || events.Revision != cp.ExpectedRevision)
            return Fail("stale-revision", "Current activity or event changed.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.Before } frame ||
            frame.Opening.ActivityId != pay.EventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != pay.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity)
            return Fail("invalid-timing", "Commit the exact current Before window.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted commitment.");
        if (pay.Kind == NativeCombatActivityKind.IndividualAttack &&
            (events.Stack.Count < 2 || frame.Opening.ParentId != pay.OffensiveProcedureId ||
                events.Stack[^2].Opening.ActivityId != pay.OffensiveProcedureId ||
                events.Stack[^2].Opening.ActorId != actor.ActorId ||
                events.Stack[^2].Phase != NativeCombatEventPhase.During ||
                new[] { pay.EventId, cp.CommandId, evidence }.Contains(pay.OffensiveProcedureId, StringComparer.Ordinal)))
            return Fail("invalid-timing", "Constituent must belong to the exact active paid Full-Turn event.");
        if (!authority.Authorizes(catalog, actor, events, r))
            return Fail("unauthorized", "Exact offensive procedure commitment not verified.");
        var committed = NativeCombatCommitmentResolution.Plan(actor, events, pay, cp, authority, authority);
        if (committed.Status != "resolved" || committed.Activity is null || committed.Events is null ||
            (pay.Kind == NativeCombatActivityKind.IndividualAttack) != (committed.OffensiveAttack is not null))
            return Fail(committed.Status, committed.Reason ?? "Offensive commitment rejected.");
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            actor.EncounterId, actor.ActorId, pay.OffensiveTargetId ?? actor.ActorId, pay.SourceId,
            pay.EventId, evidence, cp.CommandId, Array.AsReadOnly(new[] { pay.EventId, evidence, cp.CommandId }),
            Array.AsReadOnly(new NativeCombatExecutionRevision[] {
                new("activity", actor.ActorId, actor.Revision, committed.Activity.Revision),
                new("events", events.EncounterId, events.Revision, committed.Events.Revision)
            }));
        var candidate = new NativeOffensiveCommitmentExecutionPlan("ready-for-owner-commit", envelope,
            committed.Activity, committed.Events, committed.OffensiveAttack);
        return authority.CanReceiveAtomically(catalog, actor, events, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Offensive commitment and grant receiving must be atomic.");
    }

    // Charge and Whirlwind use actual shared attack rolls. Coup de Grace has
    // no natural attack roll; use its dedicated automatic critical procedure.
    public static NativeOffensiveHitExecutionPlan PlanHit(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState current, long mappingRevision,
        NativeOffensiveHitExecutionRequest request, INativeOffensiveExecutionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeOffensiveHitExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeOffensiveFullTurn.ValidGrant(r.Grant) ||
            current is not { Events: { } events, Activities: { } activities } ||
            r.Target is not { Target: { } target, Actor: { } actorBinding } context ||
            r.Health is not { Damage: { Damage: { Attack: { } attack } damage }, Checkpoint: { } cp } ||
            r.Health.Recovery is not null ||
            !Id(r.RollReceiptId) ||
            actorBinding.CombatantId != r.Grant.ActorId || target.TargetId != r.Grant.TargetId ||
            r.Grant.EncounterId != events.EncounterId || attack.OffensiveGrant != r.Grant ||
            attack.EventId != r.Grant.EventId || attack.SourceId != r.Grant.SourceId ||
            attack.AttackerId != r.Grant.ActorId || attack.DefenderId != r.Grant.TargetId ||
            damage.Origin != NativeDamageOriginKind.Attack ||
            cp.Operation != NativeCombatEventOperation.Resolve || cp.Outcome != NativeCombatEventOutcome.Completed ||
            cp.ActivityId != r.Grant.EventId ||
            new[] { r.RollReceiptId, r.Grant.ProcedureId, r.Grant.EventId, damage.EventId, cp.CommandId }
                .Distinct(StringComparer.Ordinal).Count() != 5 ||
            activities.Any(a => a is null) ||
            activities.Select(a => a.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            activities.SingleOrDefault(a => a.ActorId == r.Grant.ActorId) is not { } actor)
            return Fail("invalid-input", "Exact granted attack, historical roll and mapped hit damage required.");
        if (r.Grant.Kind == NativeOffensiveFullTurnKind.CoupDeGrace)
            return Fail("automatic-critical-required", "Use the distinct automatic critical and Fortitude consequence procedure.");
        if (actor.Revision != r.ExpectedActorRevision || mappingRevision != r.ExpectedMappingRevision ||
            mappingRevision != context.ExpectedMappingRevision)
            return Fail("stale-revision", "Actor or mapping changed.");
        if (actor.OffensiveFullTurn is not { } procedure || procedure.Id != r.Grant.ProcedureId ||
            procedure.SourceId != r.Grant.SourceId || procedure.Declaration.Kind != r.Grant.Kind ||
            !procedure.AttemptedTargetIds.Contains(r.Grant.TargetId, StringComparer.Ordinal) ||
            events.Stack is not { Count: >= 2 } stack || stack[^1].Opening.ActivityId != r.Grant.EventId ||
            stack[^1].Opening.ParentId != r.Grant.ProcedureId || stack[^2].Opening.ActivityId != r.Grant.ProcedureId ||
            stack[^2].Phase != NativeCombatEventPhase.During ||
            stack[^1].Phase != NativeCombatEventPhase.During || stack[^1].ProvisionalEvidenceId != r.RollReceiptId)
            return Fail("invalid-timing", "Exact active paid constituent and committed roll required.");
        if (stack[^1].NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted attack first.");
        if (!authority.Authorizes(catalog, current, r))
            return Fail("unauthorized", "Actual unconsumed constituent and historical roll not verified.");
        var staged = NativeCombatTargetExecution.PlanOrdinary(catalog, context, mappingRevision, current, r.Health, authority);
        if (staged.Status != "ready-for-owner-commit" || staged.Ordinary is not { Envelope: { } envelope } ordinary)
            return Fail(staged.Status, staged.Reason ?? "Mapped hit settlement rejected.");
        if (envelope.NewReceiptIds.Any(id => id == r.RollReceiptId || id == r.Grant.EventId || id == r.Grant.ProcedureId))
            return Fail("invalid-input", "Dependent receipt aliases a previously committed grant or roll.");
        var candidate = new NativeOffensiveHitExecutionPlan("ready-for-owner-commit", ordinary, r.Grant);
        return authority.CanReceiveAtomically(catalog, current, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Constituent grant and complete hit receiving must be atomic.");
    }
}
