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

public sealed record NativeOffensiveMissExecutionRequest(NativeCombatTargetContext Target,
    long ExpectedMappingRevision, long ExpectedActorRevision, long ExpectedTargetRevision,
    NativeOffensiveAttackGrant Grant, string RollReceiptId, NativeVerifiedCombatAttackRequest Attack,
    NativeCombatEventCommand Resolution);

public sealed record NativeOffensiveMissExecutionPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeCombatEventState? Events = null,
    NativeOffensiveAttackGrant? ConsumedGrant = null, NativeVerifiedCombatAttackResult? Attack = null,
    string? Reason = null);

public interface INativeOffensiveMissExecutionAuthority : INativeOffensiveExecutionAuthority
{
    // Verify the exact historical committed roll, current source/target and
    // actually issued unconsumed grant. If an applicable miss rider or other
    // dependent consequence requires additional receiving, this ordinary
    // no-damage path must not bypass it.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeOffensiveMissExecutionRequest request);

    // Commit the consumed grant and terminal event with all required owner
    // receipts atomically. No health mutation, repeat roll or extra payment.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeOffensiveMissExecutionRequest request,
        NativeOffensiveMissExecutionPlan candidate);
}

// A retained closed child, not a new result or permission to consume the
// grant again. The owner verifies the actual closure and settlement receipts.
public sealed record NativeOffensiveCompletedConstituent(NativeOffensiveAttackGrant Grant,
    NativeCombatEventFrame ClosedEvent, string ClosureReceiptId);

public sealed record NativeOffensiveCompletionExecutionRequest(string RulesetId, string Fingerprint,
    long ExpectedActorRevision, string ProcedureId,
    IReadOnlyList<NativeOffensiveCompletedConstituent> Constituents, NativeCombatEventCommand Checkpoint,
    IReadOnlyList<NativeCombatConstituentHistory>? Dispositions = null);

public sealed record NativeOffensiveCompletionExecutionPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeCombatEventState? Events = null,
    NativeCombatEventFrame? ClosedEvent = null, string? Reason = null,
    NativeCombatActivityState? Activity = null);

public interface INativeOffensiveCompletionAuthority : INativeCombatEventAuthority
{
    // Verify the exact paid declaration, all actually issued and consumed
    // grants and their historical closed outcomes, the Charge approach when
    // applicable, current eligibility, all applicable dependent consequences,
    // and that the requested parent checkpoint is authorized and not replayed.
    // For interrupted parents, Dispositions records every original selected
    // target, including actual nonexecution; Constituents retains every
    // issued grant regardless of its terminal outcome. Verify both histories
    // and any source-authorized resumption; never infer refunds or substitution.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeOffensiveCompletionExecutionRequest request);
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeOffensiveCompletionExecutionRequest request,
        NativeOffensiveCompletionExecutionPlan candidate);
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
        var timing = ValidateConstituent(actor, events, r.Grant, r.RollReceiptId);
        if (timing is not null)
            return Fail(timing, "Exact active paid constituent and committed roll required; reevaluate interruptions first.");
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

    // Shared live parent/child gate for ordinary hit and miss receiving.
    private static string? ValidateConstituent(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeOffensiveAttackGrant grant, string rollReceiptId)
    {
        if (!NativeCombatActivityResolution.Valid(actor) ||
            actor.EncounterId != grant.EncounterId || events.EncounterId != grant.EncounterId ||
            actor.ActorId != grant.ActorId ||
            actor.OffensiveFullTurn is not { } procedure || procedure.Id != grant.ProcedureId ||
            procedure.SourceId != grant.SourceId || procedure.Declaration.Kind != grant.Kind ||
            !procedure.AttemptedTargetIds.Contains(grant.TargetId, StringComparer.Ordinal) ||
            events.Stack is not { Count: >= 2 } stack ||
            stack[^1] is not { Opening: { } child } frame ||
            stack[^2] is not { Opening: { } parent } root ||
            child.ActivityId != grant.EventId || child.ParentId != grant.ProcedureId ||
            child.ActorId != grant.ActorId || child.SourceId != grant.SourceId ||
            child.Kind != NativeCombatEventKind.Activity ||
            parent.ActivityId != grant.ProcedureId || parent.ActorId != grant.ActorId ||
            parent.SourceId != grant.SourceId || parent.Kind != NativeCombatEventKind.Activity ||
            root.Phase != NativeCombatEventPhase.During ||
            frame.Phase != NativeCombatEventPhase.During || frame.ProvisionalEvidenceId != rollReceiptId)
            return "invalid-timing";
        return frame.NeedsReevaluation ? "reevaluation-required" : null;
    }

    public static NativeOffensiveMissExecutionPlan PlanMiss(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeCombatEventState events,
        long mappingRevision, NativeOffensiveMissExecutionRequest request, INativeOffensiveMissExecutionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeOffensiveMissExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeOffensiveFullTurn.ValidGrant(r.Grant) ||
            r.Target is not { Actor: { } actorBinding, TargetCombatant: { } targetBinding, Target: { } binding } context ||
            r.Attack is not { } attack || r.Resolution is not { } cp ||
            actorBinding.CombatantId != r.Grant.ActorId || targetBinding.CombatantId != r.Grant.TargetId ||
            binding.TargetId != r.Grant.TargetId || binding.Kind != NativeCombatTargetKind.Creature ||
            actor.ActorId != r.Grant.ActorId || target.ActorId != r.Grant.TargetId ||
            attack.OffensiveGrant != r.Grant || attack.EncounterId != r.Grant.EncounterId ||
            attack.EventId != r.Grant.EventId || attack.SourceId != r.Grant.SourceId ||
            attack.AttackerId != r.Grant.ActorId || attack.DefenderId != r.Grant.TargetId ||
            cp.EncounterId != r.Grant.EncounterId || cp.ActivityId != r.Grant.EventId ||
            cp.Operation != NativeCombatEventOperation.Resolve || cp.Outcome != NativeCombatEventOutcome.Completed ||
            !Id(r.RollReceiptId) || !Id(cp.CommandId) || !Id(cp.EvidenceId) ||
            new[] { r.Grant.ProcedureId, r.Grant.EventId, r.RollReceiptId, cp.CommandId, cp.EvidenceId! }
                .Distinct(StringComparer.Ordinal).Count() != 5)
            return Fail("invalid-input", "Exact granted attack, historical roll and distinct completion receipts required.");
        if (r.Grant.Kind == NativeOffensiveFullTurnKind.CoupDeGrace)
            return Fail("automatic-critical-required", "Coup de Grace has no ordinary attack roll.");
        if (actor.Revision != r.ExpectedActorRevision || target.Revision != r.ExpectedTargetRevision ||
            events.Revision != cp.ExpectedRevision || mappingRevision != r.ExpectedMappingRevision ||
            mappingRevision != context.ExpectedMappingRevision)
            return Fail("stale-revision", "Actor, target, mapping or event changed.");
        var timing = ValidateConstituent(actor, events, r.Grant, r.RollReceiptId);
        if (timing is not null)
            return Fail(timing, "Exact active paid constituent and committed roll required; reevaluate interruptions first.");
        var mapping = NativeCombatTargetExecution.Validate(catalog, context, actor, target, events,
            mappingRevision, authority);
        if (mapping is not null)
            return Fail(mapping, "Exact current combatant and target mapping required.");
        if (!authority.Authorizes(catalog, actor, target, events, r))
            return Fail("unauthorized", "Historical roll, unconsumed grant and complete miss consequences not verified.");
        var rolled = NativeVerifiedCombatAttack.Resolve(catalog, attack, authority);
        if (rolled.Status != "resolved" || rolled.Attack?.Hit != false)
            return Fail(rolled.Status == "resolved" ? "invalid-input" : rolled.Status,
                rolled.Reason ?? "Only an ordinary resolved miss is eligible.");
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } next)
            return Fail(advanced.Status, advanced.Reason ?? "Attack completion rejected.");
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            events.EncounterId, actor.ActorId, target.ActorId, r.Grant.SourceId,
            r.Grant.EventId, cp.EvidenceId!, cp.CommandId,
            Array.AsReadOnly(new[] { cp.EvidenceId!, cp.CommandId }),
            Array.AsReadOnly(new NativeCombatExecutionRevision[] {
                new("activity", actor.ActorId, actor.Revision, actor.Revision),
                new("activity", target.ActorId, target.Revision, target.Revision),
                new("target-mapping", context.MappingOwnerId, mappingRevision, mappingRevision),
                new("events", events.EncounterId, events.Revision, next.Revision)
            }));
        var candidate = new NativeOffensiveMissExecutionPlan("ready-for-owner-commit", envelope, next, r.Grant, rolled);
        return authority.CanReceiveAtomically(catalog, actor, target, events, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Constituent grant and complete miss receiving must be atomic.");
    }

    // Resolve a fully executed ordinary offensive procedure, then separately
    // close its After window. The existing Full-Turn restriction, expenditure
    // and Charge exposure survive to their existing logical boundaries.
    // Partial/interrupted procedures need their actual authorized disposition;
    // this path does not forfeit unused targets or infer refund/resumption.
    public static NativeOffensiveCompletionExecutionPlan PlanCompletion(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatEventState events,
        NativeOffensiveCompletionExecutionRequest request, INativeOffensiveCompletionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeOffensiveCompletionExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (r.RulesetId != catalog.RulesetId || r.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (!NativeCombatActivityResolution.Valid(actor) ||
            actor.OffensiveFullTurn is not { } procedure || procedure.Id != r.ProcedureId ||
            actor.EncounterId != events.EncounterId || !Id(r.ProcedureId) ||
            r.Checkpoint is not { } cp || cp.EncounterId != actor.EncounterId ||
            cp.ActivityId != r.ProcedureId || !Id(cp.CommandId) || !Id(cp.EvidenceId) ||
            !(cp.Operation == NativeCombatEventOperation.Resolve && cp.Outcome is not null ||
                cp.Operation == NativeCombatEventOperation.Reevaluate &&
                    cp.Reevaluation is NativeCombatReevaluation.Delay or NativeCombatReevaluation.Fail or NativeCombatReevaluation.Cancel ||
                cp.Operation == NativeCombatEventOperation.Close && cp.Outcome is null) ||
            r.Constituents is null || r.Constituents.Count > procedure.Declaration.TargetIds.Count)
            return Fail("invalid-input", "Exact paid Full-Turn occurrence and terminal parent checkpoint required.");
        if (actor.Revision != r.ExpectedActorRevision || events.Revision != cp.ExpectedRevision)
            return Fail("stale-revision", "Activity or event changed.");
        if (events.Stack?.LastOrDefault() is not { Opening: { } opening } frame ||
            opening.ActivityId != procedure.Id || opening.ActorId != actor.ActorId ||
            opening.SourceId != procedure.SourceId || opening.Kind != NativeCombatEventKind.Activity ||
            (cp.Operation == NativeCombatEventOperation.Close ? frame.Phase != NativeCombatEventPhase.After :
                frame.Phase != NativeCombatEventPhase.During))
            return Fail("invalid-timing", "Current parent must be the exact paid procedure in its eligible window.");
        if (cp.Operation != NativeCombatEventOperation.Close && procedure.Resolved ||
            cp.Operation == NativeCombatEventOperation.Close && frame.Outcome != NativeCombatEventOutcome.Completed && !procedure.Resolved)
            return Fail("invalid-timing", "The terminal procedure state must be received before final closure.");
        if (frame.NeedsReevaluation && cp.Operation != NativeCombatEventOperation.Reevaluate)
            return Fail("reevaluation-required", "Reevaluate the parent after the constituent closes.");
        var outcome = cp.Operation == NativeCombatEventOperation.Close ? frame.Outcome :
            cp.Operation == NativeCombatEventOperation.Reevaluate ? cp.Reevaluation switch
            {
                NativeCombatReevaluation.Delay => NativeCombatEventOutcome.Delayed,
                NativeCombatReevaluation.Fail => NativeCombatEventOutcome.Failed,
                NativeCombatReevaluation.Cancel => NativeCombatEventOutcome.Cancelled,
                _ => (NativeCombatEventOutcome?)null
            } : cp.Outcome;
        if (outcome == NativeCombatEventOutcome.Completed &&
            (procedure.AttemptedTargetIds.Count != procedure.Declaration.TargetIds.Count ||
                procedure.Declaration.Kind == NativeOffensiveFullTurnKind.Charge && !procedure.ApproachCompleted))
            return Fail("incomplete-procedure", "Not all selected constituents and prerequisites have been attempted.");
        if (r.Dispositions is null && outcome != NativeCombatEventOutcome.Completed)
            return Fail("incomplete-procedure", "Interrupted parents require exact historical disposition for every selected target.");
        if (r.Constituents.Count != procedure.AttemptedTargetIds.Count)
            return Fail("invalid-input", "Every attempted target requires its actual historical closed constituent.");
        var grants = new Dictionary<string, NativeOffensiveCompletedConstituent>(StringComparer.Ordinal);
        foreach (var receipt in r.Constituents)
        {
            if (receipt is not { Grant: { } grant, ClosedEvent: { Opening: { } child } closed } ||
                !NativeOffensiveFullTurn.ValidGrant(grant) || grant.ProcedureId != procedure.Id ||
                grant.EncounterId != actor.EncounterId || grant.ActorId != actor.ActorId ||
                grant.SourceId != procedure.SourceId || grant.Kind != procedure.Declaration.Kind ||
                !procedure.AttemptedTargetIds.Contains(grant.TargetId, StringComparer.Ordinal) ||
                !grants.TryAdd(grant.TargetId, receipt) ||
                child.ActivityId != grant.EventId || child.ActorId != grant.ActorId ||
                child.SourceId != grant.SourceId || child.ParentId != procedure.Id ||
                child.Kind != NativeCombatEventKind.Activity || child.Timing != NativeCombatEventPhase.During ||
                closed.Phase != NativeCombatEventPhase.After || closed.NeedsReevaluation ||
                !Id(closed.ResolutionEvidenceId) || !Id(receipt.ClosureReceiptId))
                return Fail("invalid-input", "Exact issued grant and actual closed child required per attempted target.");
        }
        // Backward-compatible successful callers already supply the complete
        // child history. Interrupted callers must provide explicit
        // nonexecution/disposition receipts, never fabricated missed attacks.
        var dispositions = r.Dispositions ?? r.Constituents.Select(receipt =>
            new NativeCombatConstituentHistory(new[] { receipt.Grant.TargetId },
                NativeCombatConstituentDisposition.Completed, receipt.ClosedEvent.ResolutionEvidenceId!,
                receipt.Grant.EventId, receipt.ClosedEvent, receipt.ClosureReceiptId)).ToArray();
        foreach (var h in dispositions)
        {
            if (h is null || h.OpportunityIds is not { Count: 1 } ||
                !Id(h.OpportunityIds[0]))
                return Fail("invalid-input", "Each selected offensive target is one source-defined constituent.");
            bool attempted = grants.TryGetValue(h.OpportunityIds[0], out var receipt);
            if (attempted != (h.CommitmentReceiptId is not null) ||
                attempted && (h.CommitmentReceiptId != receipt!.Grant.EventId ||
                    h.ClosedEvent != receipt.ClosedEvent || h.ClosureReceiptId != receipt.ClosureReceiptId))
                return Fail("invalid-input", "Disposition must agree with the exact issued and attempted grant.");
            if (outcome == NativeCombatEventOutcome.Completed &&
                h.Disposition != NativeCombatConstituentDisposition.Completed)
                return Fail("incomplete-procedure", "A completed offensive Full-Turn procedure requires completed source-defined constituents.");
        }
        var historyError = NativeCombatParentCompletion.Validate(events,
            new(actor.ActorId, procedure.SourceId, procedure.Declaration.TargetIds, dispositions, cp));
        if (historyError is not null)
            return Fail("invalid-input", historyError);
        if (!authority.Authorizes(catalog, actor, events, r))
            return Fail("unauthorized", "Actual paid declaration, closed constituent history or parent completion not verified.");
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } next)
            return Fail(advanced.Status, advanced.Reason ?? "Parent checkpoint rejected.");
        // A successful procedure has already exhausted every prescribed grant
        // and approach. Preserve its historical read-only completion contract.
        // An interrupted procedure must explicitly disable unissued constituents.
        var nextActor = cp.Operation == NativeCombatEventOperation.Close || outcome == NativeCombatEventOutcome.Completed
            ? actor : actor with
        {
            Revision = actor.Revision + 1,
            OffensiveFullTurn = procedure with { Resolved = true }
        };
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            actor.EncounterId, actor.ActorId, actor.ActorId, procedure.SourceId,
            procedure.Id, cp.EvidenceId!, cp.CommandId,
            Array.AsReadOnly(new[] { cp.EvidenceId!, cp.CommandId }),
            Array.AsReadOnly(new NativeCombatExecutionRevision[] {
                new("activity", actor.ActorId, actor.Revision, nextActor.Revision),
                new("events", events.EncounterId, events.Revision, next.Revision)
            }));
        var candidate = new NativeOffensiveCompletionExecutionPlan("ready-for-owner-commit",
            envelope, next, advanced.ClosedEvent, Activity: nextActor);
        return authority.CanReceiveAtomically(catalog, actor, events, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Parent checkpoint and all receipts require atomic receiving.");
    }
}
