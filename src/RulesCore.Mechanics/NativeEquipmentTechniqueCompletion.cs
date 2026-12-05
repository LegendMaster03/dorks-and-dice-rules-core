using RulesCore.Content;

namespace RulesCore.Mechanics;

// A consumed constituent's actual terminal result and closed event. The
// owner verifies the historical records and all due follow-up consequences.
// A completed miss or unsuccessful contest is a completed constituent.
// No failed/cancelled/delayed event becomes completion evidence by itself.
internal sealed record NativeEquipmentCompletedChild(NativeEquipmentTechniqueChild Child,
    NativeCombatEventFrame ClosedEvent, string CloseCommandId, string CloseEvidenceId,
    NativeEquipmentTechniqueAttackPlan? Attack = null, NativeProjectileHitPlan? Projectile = null,
    NativeEquipmentTechniqueContestPlan? Contest = null);
internal sealed record NativeEquipmentTechniqueCompletionRequest(string RulesetId, string Fingerprint,
    long ExpectedActivityRevision, NativeEquipmentTechniqueCommitmentPlan Commitment,
    IReadOnlyList<NativeEquipmentCompletedChild> Children, NativeCombatEventCommand Checkpoint);
internal sealed record NativeEquipmentTechniqueCompletionPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeCombatEventState? Events = null,
    NativeCombatEventFrame? ClosedEvent = null, string? Reason = null);
internal interface INativeEquipmentTechniqueCompletionAuthority : INativeCombatEventAuthority
{
    // Verify the actual committed declaration and paid costs, source and
    // ordered history, exact consumed children and their actual terminal
    // and closure receipts, all due child follow-up effects, no unresolved
    // dependencies, and non-replay. The current actor need not retain the
    // historical holding revision after legitimate projectile expenditure.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentTechniqueCompletionRequest request);
    // Atomically retain the exact parent checkpoint and new receipts;
    // the original paid declaration and completed children are read-only.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentTechniqueCompletionRequest request,
        NativeEquipmentTechniqueCompletionPlan candidate);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentTechniqueCompletionPlan PlanTechniqueCompletion(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentTechniqueCompletionRequest request,
        INativeEquipmentTechniqueCompletionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentTechniqueCompletionPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (r.RulesetId != catalog.RulesetId || r.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            r.Commitment is not { Status: "resolved", Activity: { } paid, Events: { } committedEvents,
                Technique: { Status: "staged", Use: { } activation, Source: { } source, Steps: { } steps },
                Children: { Count: >= 1 and <= 3 } children } ||
            paid.ActorId != actor.ActorId || paid.EncounterId != actor.EncounterId ||
            paid.Revision > actor.Revision || committedEvents.EncounterId != actor.EncounterId ||
            committedEvents.Revision > events.Revision ||
            activation.ActorId != actor.ActorId || activation.OperationId == Guid.Empty ||
            !ValidId(activation.EventId) || !ValidId(activation.TraitId) || !ValidId(activation.ProfileId) ||
            !ValidId(activation.HoldingId) || activation.HoldingRevision < 0 ||
            !catalog.TryGetById(activation.TraitId, out var trait) || trait?.Category != "trait" ||
            source.ProfileId != activation.ProfileId || children.Count != steps.Count ||
            r.Children is null || r.Children.Count > children.Count ||
            r.Checkpoint is not { } cp || cp.EncounterId != actor.EncounterId ||
            cp.ActivityId != activation.EventId || !ValidId(cp.CommandId) || !ValidId(cp.EvidenceId) ||
            !(cp.Operation == NativeCombatEventOperation.Resolve && cp.Outcome == NativeCombatEventOutcome.Completed ||
                cp.Operation == NativeCombatEventOperation.Close && cp.Outcome is null))
            return Fail("invalid-input", "Exact paid technique declaration and ordinary completion checkpoint required.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != cp.ExpectedRevision)
            return Fail("stale-revision", "Activity or event changed.");
        if (events.Stack?.LastOrDefault() is not { Opening: { } opening } frame ||
            opening.ActivityId != activation.EventId || opening.ActorId != actor.ActorId ||
            opening.SourceId != activation.TraitId || opening.Kind != NativeCombatEventKind.Activity ||
            (cp.Operation == NativeCombatEventOperation.Resolve ? frame.Phase != NativeCombatEventPhase.During :
                frame.Phase != NativeCombatEventPhase.After || frame.Outcome != NativeCombatEventOutcome.Completed))
            return Fail("invalid-timing", "Current parent must be the exact paid declaration in its eligible window.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the parent after the constituent closes.");
        if (committedEvents.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During } declared ||
            declared.Opening != opening || !ValidId(declared.ProvisionalEvidenceId) ||
            declared.NeedsReevaluation || frame.ProvisionalEvidenceId != declared.ProvisionalEvidenceId)
            return Fail("invalid-input", "Exact original committed parent checkpoint required.");
        if (r.Children.Count != children.Count)
            return Fail("incomplete-procedure", "Every declared constituent requires its actual terminal and closure receipt.");
        var historical = new HashSet<string>(StringComparer.Ordinal) { activation.EventId };
        if (activation.OriginatingAttackId is { } original && !historical.Add(original) ||
            r.Commitment.BonusPaymentEventId is { } bonus && !historical.Add(bonus))
            return Fail("invalid-input", "Original declaration and payment identities must be distinct.");
        if (r.Commitment.Technique!.OrdinaryAttackCommitment is { } ordinary)
        {
            if (!ValidId(ordinary.AttackActionId) || !historical.Add(ordinary.AttackActionId) ||
                ordinary.OpportunityIds is null || ordinary.OpportunityIds.Any(x => !ValidId(x) || !historical.Add(x)))
                return Fail("invalid-input", "Exact distinct original ordinary opportunity identities required.");
        }
        // Reserve all child IDs before inspecting result/closure IDs so an
        // earlier result cannot alias a later declared constituent.
        for (int i = 0; i < children.Count; i++)
        {
            if (children[i] is not { Step: { } step } child ||
                child.StepIndex != i || step != steps[i] || !Enum.IsDefined(step.Kind) ||
                !ValidId(step.TargetId) || step.TargetId == actor.ActorId || step.ProfileId != activation.ProfileId ||
                child.ParentOperationId != activation.OperationId ||
                child.DeclarationEventId != activation.EventId || child.TraitId != activation.TraitId ||
                child.ActorId != actor.ActorId || child.HoldingId != activation.HoldingId ||
                child.HoldingRevision != activation.HoldingRevision || !ValidId(child.ChildEventId) ||
                !historical.Add(child.ChildEventId))
                return Fail("invalid-input", "Exact ordered children of the original paid declaration required.");
        }
        foreach (var id in new[] { opening.EvidenceId, frame.ProvisionalEvidenceId,
            frame.ResolutionEvidenceId, frame.ReevaluationEvidenceId })
            if (id is not null) historical.Add(id);
        // A shared physical projectile may have multiple deliveries, but each
        // constituent must consume its own nonempty release/continuation receipt.
        var projectileDeliveries = new HashSet<Guid>();
        long lastRevision = committedEvents.Revision;
        for (int i = 0; i < children.Count; i++)
        {
            var child = children[i];
            var receipt = r.Children[i];
            if (receipt is null || receipt.Child != child ||
                receipt.ClosedEvent is not { Opening: { } childOpening, Phase: NativeCombatEventPhase.After,
                    Outcome: NativeCombatEventOutcome.Completed, NeedsReevaluation: false } closed ||
                childOpening.ActivityId != child.ChildEventId || childOpening.ActorId != actor.ActorId ||
                childOpening.SourceId != activation.TraitId || childOpening.ParentId != activation.EventId ||
                childOpening.Kind != NativeCombatEventKind.Activity || childOpening.Timing != NativeCombatEventPhase.During ||
                !ValidId(closed.ResolutionEvidenceId) || !ValidId(receipt.CloseCommandId) || !ValidId(receipt.CloseEvidenceId))
                return Fail("invalid-child-order", "Exact completed and closed child required in declaration order.");
            if (!historical.Add(closed.ResolutionEvidenceId!) ||
                !historical.Add(receipt.CloseCommandId) || !historical.Add(receipt.CloseEvidenceId))
                return Fail("duplicate-event", "Child resolution and closure receipts must be distinct.");
            bool attackStep = child.Step.Kind is NativeEquipmentTechniqueStepKind.Attack or
                NativeEquipmentTechniqueStepKind.ExcessDamageTransferAttack;
            NativeCombatEventState? settled = null;
            if (attackStep && receipt is { Attack: { Status: "resolved", ConsumedChild: { } consumed,
                    Attack: { Attack: { Hit: bool hit } } attackResult } a, Projectile: null, Contest: null } &&
                consumed == child && (hit ? a.Damage is { Status: "resolved" } : a.Damage is null))
                settled = a.Events;
            else if (child.Step.Kind == NativeEquipmentTechniqueStepKind.Attack &&
                receipt is { Attack: null, Projectile: { Status: "resolved", ConsumedChild: { } shot,
                    ConsumedReleaseOperationId: not null, Attack: { Attack: { Hit: bool projectileHit } } } p,
                    Contest: null } && shot == child &&
                (projectileHit ? p.Damage is { Status: "resolved" } : p.Damage is null))
            {
                if (p.ConsumedReleaseOperationId == Guid.Empty)
                    return Fail("invalid-input", "Exact nonempty projectile delivery receipt required.");
                if (!projectileDeliveries.Add(p.ConsumedReleaseOperationId!.Value))
                    return Fail("duplicate-event", "Projectile delivery receipt cannot complete multiple constituents.");
                settled = p.Events;
            }
            else if (!attackStep && receipt is { Attack: null, Projectile: null,
                Contest: { Status: "resolved", ConsumedChild: { } contested, Succeeded: not null } c } && contested == child)
                settled = c.Events;
            if (settled is null || settled.EncounterId != actor.EncounterId ||
                settled.Revision <= lastRevision || settled.Revision >= events.Revision ||
                settled.Stack is not { Count: >= 2 } || settled.Stack[^1] != closed ||
                settled.Stack[^2].Opening != opening || settled.Stack[^2].Phase != NativeCombatEventPhase.During)
                return Fail("invalid-input", "Exact historical typed child settlement and resulting terminal event required.");
            lastRevision = settled.Revision;
            historical.Add(childOpening.EvidenceId);
            if (closed.ProvisionalEvidenceId is { } provisional) historical.Add(provisional);
            if (closed.ReevaluationEvidenceId is { } reevaluation) historical.Add(reevaluation);
        }
        // Include every historical roll/opening in the new receipt check.
        // The authoritative ledger verifies identities not carried in these
        // snapshots (including source-specific consequences and payments).
        if (cp.CommandId == cp.EvidenceId || historical.Contains(cp.CommandId) || historical.Contains(cp.EvidenceId!))
            return Fail("duplicate-event", "Parent completion requires distinct new receipts.");
        if (!authority.Authorizes(catalog, actor, events, r))
            return Fail("unauthorized", "Actual paid declaration, closed history or complete consequences not verified.");
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } next)
            return Fail(advanced.Status, advanced.Reason ?? "Parent checkpoint rejected.");
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            actor.EncounterId, actor.ActorId, actor.ActorId, activation.TraitId, activation.EventId,
            cp.EvidenceId!, cp.CommandId, Array.AsReadOnly(new[] { cp.CommandId, cp.EvidenceId! }),
            Array.AsReadOnly(new NativeCombatExecutionRevision[] {
                new("activity", actor.ActorId, actor.Revision, actor.Revision),
                new("events", events.EncounterId, events.Revision, next.Revision)
            }));
        var candidate = new NativeEquipmentTechniqueCompletionPlan("ready-for-owner-commit", envelope, next, advanced.ClosedEvent);
        return authority.CanReceiveAtomically(catalog, actor, events, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Parent completion and new receipts require atomic receiving.");
    }
}
