using RulesCore.Content;

namespace RulesCore.Mechanics;

// A consumed constituent's actual terminal result and closed event. The
// owner verifies the historical records and all due follow-up consequences.
// A completed miss or unsuccessful contest is a completed constituent.
// No failed/cancelled/delayed event becomes completion evidence by itself.
// A historical owner-verified nonexecution decision is not a new
// entitlement to decline a mandatory effect or to skip an actual contest.
internal enum NativeEquipmentFollowUpDisposition { Ineligible, Declined }
internal sealed record NativeEquipmentNoFollowUp(NativeEquipmentTechniqueChild Child,
    NativeEquipmentFollowUpDisposition Disposition, string ReceiptId);
internal sealed record NativeEquipmentCompletedFollowUp(NativeCombatEventFrame ClosedEvent,
    string CloseCommandId, string CloseEvidenceId,
    NativeEquipmentFollowUpExecutionPlan? Contest = null, NativeEquipmentTimedMasteryPlan? Timed = null);
internal sealed record NativeEquipmentCompletedChild(NativeEquipmentTechniqueChild Child,
    NativeCombatEventFrame ClosedEvent, string CloseCommandId, string CloseEvidenceId,
    NativeEquipmentTechniqueAttackPlan? Attack = null, NativeProjectileHitPlan? Projectile = null,
    NativeEquipmentTechniqueContestPlan? Contest = null,
    NativeEquipmentCompletedFollowUp? FollowUp = null, NativeEquipmentNoFollowUp? NoFollowUp = null);
// An actually opened but non-completed constituent retains its terminal
// state, actual closure and any already-committed physical consequences.
// No replay, synthetic miss, refund or new entitlement follows closure.
internal sealed record NativeEquipmentInterruptedChild(NativeEquipmentTechniqueChild Child,
    NativeCombatEventState TerminalEvents, NativeCombatEventState ClosedEvents,
    string CloseCommandId, string CloseEvidenceId,
    IReadOnlyList<string> OtherConsequenceReceiptIds,
    NativeProjectileReleasePlan? ProjectileRelease = null);
internal sealed record NativeEquipmentTechniquePrefix(
    IReadOnlyList<NativeEquipmentCompletedChild> Completed,
    IReadOnlyList<NativeCombatConstituentHistory>? Dispositions = null,
    IReadOnlyList<NativeEquipmentInterruptedChild>? Interrupted = null);

internal sealed record NativeEquipmentTechniqueCompletionRequest(string RulesetId, string Fingerprint,
    long ExpectedActivityRevision, NativeEquipmentTechniqueCommitmentPlan Commitment,
    IReadOnlyList<NativeEquipmentCompletedChild> Children, NativeCombatEventCommand Checkpoint,
    IReadOnlyList<NativeCombatConstituentHistory>? Dispositions = null,
    IReadOnlyList<NativeEquipmentInterruptedChild>? InterruptedChildren = null);
internal sealed record NativeEquipmentTechniqueCompletionPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeCombatEventState? Events = null,
    NativeCombatEventFrame? ClosedEvent = null, string? Reason = null);
internal interface INativeEquipmentTechniqueCompletionAuthority : INativeCombatEventAuthority
{
    // Verify the actual committed declaration and paid costs, source and
    // ordered history, exact consumed children and their actual terminal
    // and closure receipts, all due child follow-up effects (including any
    // committed partial consequences), source-authorized interruption and
    // nonexecution dispositions, no unresolved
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
            children.Any(c => c is null || c.Step is null || !ValidId(c.ChildEventId)) ||
            r.Children is null || r.Children.Count > children.Count ||
            r.Checkpoint is not { } cp || cp.EncounterId != actor.EncounterId ||
            cp.ActivityId != activation.EventId || !ValidId(cp.CommandId) || !ValidId(cp.EvidenceId) ||
            !(cp.Operation == NativeCombatEventOperation.Resolve && (cp.Outcome == NativeCombatEventOutcome.Completed ||
                r.Dispositions is not null && cp.Outcome is not null) ||
                cp.Operation == NativeCombatEventOperation.Close && cp.Outcome is null ||
                r.Dispositions is not null && cp.Operation == NativeCombatEventOperation.Reevaluate &&
                    cp.Reevaluation is NativeCombatReevaluation.Delay or NativeCombatReevaluation.Fail or NativeCombatReevaluation.Cancel))
            return Fail("invalid-input", "Exact paid technique declaration and terminal checkpoint required.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != cp.ExpectedRevision)
            return Fail("stale-revision", "Activity or event changed.");
        if (events.Stack?.LastOrDefault() is not { Opening: { } opening } frame ||
            opening.ActivityId != activation.EventId || opening.ActorId != actor.ActorId ||
            opening.SourceId != activation.TraitId || opening.Kind != NativeCombatEventKind.Activity ||
            (cp.Operation == NativeCombatEventOperation.Close ?
                frame.Phase != NativeCombatEventPhase.After || r.Dispositions is null && frame.Outcome != NativeCombatEventOutcome.Completed :
                frame.Phase != NativeCombatEventPhase.During))
            return Fail("invalid-timing", "Current parent must be the exact paid declaration in its eligible window.");
        if (frame.NeedsReevaluation && cp.Operation != NativeCombatEventOperation.Reevaluate)
            return Fail("reevaluation-required", "Reevaluate the parent after the constituent closes.");
        if (committedEvents.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During } declared ||
            declared.Opening != opening || !ValidId(declared.ProvisionalEvidenceId) ||
            declared.NeedsReevaluation || frame.ProvisionalEvidenceId != declared.ProvisionalEvidenceId)
            return Fail("invalid-input", "Exact original committed parent checkpoint required.");
        var dispositions = r.Dispositions;
        var interruptedChildren = r.InterruptedChildren ?? [];
        if (interruptedChildren.Count > children.Count ||
            interruptedChildren.Any(x => x is null || x.Child is null) ||
            dispositions is null && interruptedChildren.Count != 0)
            return Fail("invalid-input", "Interrupted child history requires exact parent dispositions.");
        if (dispositions is null && r.Children.Count != children.Count)
            return Fail("incomplete-procedure", "Every declared constituent requires its actual terminal and closure receipt.");
        if (dispositions is not null)
        {
            if (dispositions.Count != children.Count)
                return Fail("incomplete-procedure", "Every declared constituent requires an exact historical disposition.");
            for (int i = 0; i < children.Count; i++)
            {
                var h = dispositions[i];
                if (h is null || h.OpportunityIds is not { Count: 1 } ids || ids[0] != children[i].ChildEventId ||
                    h.ClosedEvent is { } closed && (closed.Opening is null || closed.Opening.ActivityId != children[i].ChildEventId ||
                        closed.Opening.SourceId != activation.TraitId))
                    return Fail("invalid-child-order", "Actual dispositions must match the original ordered constituent identities.");
            }
            var interruptedIds = dispositions.Where(h => h.Disposition != NativeCombatConstituentDisposition.Completed &&
                h.ClosedEvent is not null).Select(h => h.OpportunityIds[0]);
            if (!interruptedChildren.Select(c => c.Child.ChildEventId).SequenceEqual(interruptedIds, StringComparer.Ordinal))
                return Fail("incomplete-procedure", "Every actually opened interrupted child requires its ordered terminal, closure and consequence history.");
            var completedIds = dispositions.Where(h => h.Disposition == NativeCombatConstituentDisposition.Completed)
                .Select(h => h.OpportunityIds[0]);
            if (r.Children.Any(c => c is null || c.Child is null) || !r.Children.Select(c => c.Child.ChildEventId).SequenceEqual(completedIds, StringComparer.Ordinal))
                return Fail("invalid-child-order", "Only actually completed constituents have typed completed-child records, in order.");
            if ((cp.Outcome == NativeCombatEventOutcome.Completed ||
                 cp.Operation == NativeCombatEventOperation.Close && frame.Outcome == NativeCombatEventOutcome.Completed) &&
                dispositions.Any(h => h.Disposition != NativeCombatConstituentDisposition.Completed))
                return Fail("incomplete-procedure", "Successful technique completion requires its source-defined completed constituents.");
            var historyError = NativeCombatParentCompletion.Validate(events,
                new(actor.ActorId, activation.TraitId, children.Select(c => c.ChildEventId).ToArray(), dispositions, cp));
            if (historyError is not null)
                return Fail("invalid-input", historyError);
        }
        var historyFailure = ReadTechniqueHistory(actor, events, frame, r.Commitment, r.Children,
            dispositions, interruptedChildren, children.Count, out var historical);
        if (historyFailure is not null) return historyFailure;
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
    // The same actual historical settlement and follow-up reader is used
    // both before another constituent and at terminal parent completion.
    // All declared IDs are reserved even when only a prefix is being read.
    private NativeEquipmentTechniqueCompletionPlan? ReadTechniqueHistory(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeCombatEventFrame frame, NativeEquipmentTechniqueCommitmentPlan commitment,
        IReadOnlyList<NativeEquipmentCompletedChild> completed,
        IReadOnlyList<NativeCombatConstituentHistory>? dispositions,
        IReadOnlyList<NativeEquipmentInterruptedChild> interruptedChildren, int prefixCount,
        out HashSet<string> historical)
    {
        static NativeEquipmentTechniqueCompletionPlan Fail(string status, string reason) => new(status, Reason: reason);
        var opening = frame.Opening;
        var activation = commitment.Technique!.Use!;
        var steps = commitment.Technique.Steps!;
        var children = commitment.Children!;
        var committedEvents = commitment.Events!;
        historical = new HashSet<string>(StringComparer.Ordinal) { activation.EventId };
        if (!historical.Add(activation.OperationId.ToString("D")))
            return Fail("duplicate-event", "Original activation operation must retain its own identity.");
        if (activation.OriginatingAttackId is { } original && !historical.Add(original) ||
            commitment.BonusPaymentEventId is { } bonus && !historical.Add(bonus))
            return Fail("invalid-input", "Original declaration and payment identities must be distinct.");
        if (commitment.Technique!.OrdinaryAttackCommitment is { } ordinary)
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
        bool allHits = true;
        int completedIndex = 0, interruptedIndex = 0;
        for (int i = 0; i < prefixCount; i++)
        {
            var child = children[i];
            var disposition = dispositions?[i];
            if (disposition is not null && disposition.Disposition != NativeCombatConstituentDisposition.Completed)
            {
                // Shared validation checked the actual terminal frame or
                // nonexecution disposition. Reserve those read-only receipts
                // against later typed settlements and new parent receipts.
                // The owner verifies any committed partial consequences.
                var ids = new[] { disposition.DispositionReceiptId, disposition.CommitmentReceiptId,
                    disposition.ClosureReceiptId, disposition.ClosedEvent?.ResolutionEvidenceId,
                    disposition.ClosedEvent?.ProvisionalEvidenceId, disposition.ClosedEvent?.ReevaluationEvidenceId }
                    .Where(id => id is not null && id != child.ChildEventId).Distinct(StringComparer.Ordinal);
                foreach (var id in ids)
                    if (!historical.Add(id!))
                        return Fail("duplicate-event", "Interrupted child evidence cannot alias another historical receipt.");
                if (disposition.ClosedEvent is { } interrupted)
                {
                    var partial = interruptedChildren[interruptedIndex++];
                    if (partial.Child != child ||
                        partial.TerminalEvents is not { Stack: { Count: >= 2 } terminal } ||
                        partial.ClosedEvents is not { Stack: { Count: > 0 } remaining } ||
                        partial.TerminalEvents.EncounterId != events.EncounterId ||
                        partial.ClosedEvents.EncounterId != events.EncounterId ||
                        partial.TerminalEvents.Revision <= lastRevision ||
                        partial.TerminalEvents.Revision >= long.MaxValue ||
                        partial.ClosedEvents.Revision != partial.TerminalEvents.Revision + 1 ||
                        partial.ClosedEvents.Revision > events.Revision ||
                        terminal[^1] != interrupted || terminal[^2].Opening != opening ||
                        remaining.Count != terminal.Count - 1 ||
                        !remaining.Take(remaining.Count - 1).SequenceEqual(terminal.Take(terminal.Count - 2)) ||
                        remaining[^1] != (terminal[^2] with { NeedsReevaluation = true }) ||
                        !ValidId(partial.CloseCommandId) || !ValidId(partial.CloseEvidenceId) ||
                        partial.CloseCommandId == partial.CloseEvidenceId ||
                        disposition.ClosureReceiptId != partial.CloseCommandId &&
                            disposition.ClosureReceiptId != partial.CloseEvidenceId ||
                        partial.OtherConsequenceReceiptIds is not { Count: <= 4096 } other ||
                        other.Any(id => !ValidId(id)) || other.Distinct(StringComparer.Ordinal).Count() != other.Count)
                        return Fail("invalid-input", "Exact ordered interrupted terminal event, closure and consequence receipts required.");
                    foreach (var id in new[] { partial.CloseCommandId, partial.CloseEvidenceId }
                        .Where(id => id != disposition.ClosureReceiptId))
                        if (!historical.Add(id))
                            return Fail("duplicate-event", "Interrupted closure evidence must be distinct.");
                    if (!historical.Add(interrupted.Opening.EvidenceId))
                        return Fail("duplicate-event", "Interrupted opening evidence must be distinct.");
                    foreach (var id in other)
                        if (!historical.Add(id))
                            return Fail("duplicate-event", "Partial consequence receipts must be distinct from other history.");
                    // An actually committed projectile/throw child with a
                    // provisional checkpoint must retain its physical delivery.
                    // An unopened or uncommitted declaration is not a release.
                    bool releasedDelivery = commitment.Technique!.Delivery is "projectile" or "thrown" &&
                        child.Step.Kind == NativeEquipmentTechniqueStepKind.Attack &&
                        disposition.CommitmentReceiptId is not null && interrupted.ProvisionalEvidenceId is not null;
                    if (releasedDelivery && partial.ProjectileRelease is null)
                        return Fail("incomplete-procedure", "Committed projectile constituent requires its actual release history.");
                    if (partial.ProjectileRelease is { } release)
                    {
                        if (disposition.CommitmentReceiptId is null ||
                            release is not { Status: "resolved", Receipt: { } physical, Events: { } released,
                                Activity: { } releasedActor } ||
                            physical.Child != child || physical.AttackEventId != child.ChildEventId ||
                            physical.EncounterId != events.EncounterId || physical.ActorId != actor.ActorId ||
                            physical.SourceId != child.TraitId || physical.TargetId != child.Step.TargetId ||
                            physical.ProfileId != child.Step.ProfileId ||
                            releasedActor.ActorId != actor.ActorId || releasedActor.Revision > actor.Revision ||
                            released.EncounterId != events.EncounterId || released.Revision <= lastRevision ||
                            released.Revision >= partial.TerminalEvents.Revision ||
                            released.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During } releaseFrame ||
                            releaseFrame.Opening != interrupted.Opening ||
                            releaseFrame.ProvisionalEvidenceId != physical.ReleaseEvidenceId ||
                            !ValidId(physical.ReleaseCommandId) || !ValidId(physical.ReleaseEvidenceId) ||
                            physical.ReleaseCommandId == physical.ReleaseEvidenceId ||
                            (physical.Ammunition is null ? 0 : 1) + (physical.ThrownWeapon is null ? 0 : 1) +
                                (physical.SharedDelivery is null ? 0 : 1) != 1)
                            return Fail("invalid-input", "Exact already-committed physical release required for partial receiving.");
                        var delivery = physical.Ammunition?.OperationId ?? physical.ThrownWeapon?.OperationId ??
                            physical.SharedDelivery!.ContinuationOperationId;
                        if (delivery == Guid.Empty || !projectileDeliveries.Add(delivery) ||
                            !historical.Add(delivery.ToString("D")))
                            return Fail("duplicate-event", "Partial delivery may not alias another delivery or receipt.");
                        foreach (var id in new[] { physical.ReleaseCommandId, physical.ReleaseEvidenceId }
                            .Where(id => id != disposition.CommitmentReceiptId && id != interrupted.ProvisionalEvidenceId))
                            if (!historical.Add(id))
                                return Fail("duplicate-event", "Partial release evidence must be distinct.");
                    }
                    lastRevision = partial.ClosedEvents.Revision;
                }
                allHits = false;
                continue;
            }
            var receipt = completed[completedIndex++];
            if (receipt is null || receipt.Child != child ||
                receipt.ClosedEvent is not { Opening: { } childOpening, Phase: NativeCombatEventPhase.After,
                    Outcome: NativeCombatEventOutcome.Completed, NeedsReevaluation: false } closed ||
                childOpening.ActivityId != child.ChildEventId || childOpening.ActorId != actor.ActorId ||
                childOpening.SourceId != activation.TraitId || childOpening.ParentId != activation.EventId ||
                childOpening.Kind != NativeCombatEventKind.Activity || childOpening.Timing != NativeCombatEventPhase.During ||
                !ValidId(closed.ResolutionEvidenceId) || !ValidId(receipt.CloseCommandId) || !ValidId(receipt.CloseEvidenceId))
                return Fail("invalid-child-order", "Exact completed and closed child required in declaration order.");
            if (disposition is not null && (disposition.ClosedEvent != closed ||
                disposition.ClosureReceiptId != receipt.CloseEvidenceId && disposition.ClosureReceiptId != receipt.CloseCommandId ||
                disposition.DispositionReceiptId == receipt.CloseCommandId || disposition.DispositionReceiptId == receipt.CloseEvidenceId ||
                disposition.CommitmentReceiptId == receipt.CloseCommandId || disposition.CommitmentReceiptId == receipt.CloseEvidenceId))
                return Fail("invalid-input", "Completed disposition must match the actual typed closed child.");
            if (!historical.Add(closed.ResolutionEvidenceId!) ||
                !historical.Add(receipt.CloseCommandId) || !historical.Add(receipt.CloseEvidenceId))
                return Fail("duplicate-event", "Child resolution and closure receipts must be distinct.");
            if (disposition is not null)
            {
                foreach (var id in new[] { disposition.DispositionReceiptId, disposition.CommitmentReceiptId }
                    .Where(id => id is not null && id != child.ChildEventId && id != closed.ResolutionEvidenceId &&
                        id != closed.ProvisionalEvidenceId && id != closed.ReevaluationEvidenceId &&
                        id != receipt.CloseCommandId && id != receipt.CloseEvidenceId).Distinct(StringComparer.Ordinal))
                    if (!historical.Add(id!))
                        return Fail("duplicate-event", "Completed disposition evidence cannot alias other history.");
            }
            bool attackStep = child.Step.Kind is NativeEquipmentTechniqueStepKind.Attack or
                NativeEquipmentTechniqueStepKind.ExcessDamageTransferAttack;
            NativeCombatEventState? settled = null;
            bool? childHit = null;
            if (attackStep && receipt is { Attack: { Status: "resolved", ConsumedChild: { } consumed,
                    Attack: { Attack: { Hit: bool hit } } attackResult } a, Projectile: null, Contest: null } &&
                consumed == child && (hit ? a.Damage is { Status: "resolved" } : a.Damage is null))
            {
                settled = a.Events;
                childHit = hit;
            }
            else if (child.Step.Kind == NativeEquipmentTechniqueStepKind.Attack &&
                receipt is { Attack: null, Projectile: { Status: "resolved", ConsumedChild: { } shot,
                    ConsumedReleaseOperationId: not null, Attack: { Attack: { Hit: bool projectileHit } } } p,
                    Contest: null } && shot == child &&
                (projectileHit ? p.Damage is { Status: "resolved" } : p.Damage is null))
            {
                if (p.ConsumedReleaseOperationId == Guid.Empty)
                    return Fail("invalid-input", "Exact nonempty projectile delivery receipt required.");
                if (!projectileDeliveries.Add(p.ConsumedReleaseOperationId!.Value) ||
                    !historical.Add(p.ConsumedReleaseOperationId.Value.ToString("D")))
                    return Fail("duplicate-event", "Projectile delivery receipt cannot alias another constituent or historical receipt.");
                settled = p.Events;
                childHit = projectileHit;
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
            allHits &= childHit == true;
            bool optional = activation.TraitId is "trait.equipment.battery-strike" or
                "trait.equipment.shield-slam" or "trait.equipment.skewer";
            bool potential = activation.TraitId switch
            {
                "trait.equipment.battery-strike" => i == 1 && allHits,
                "trait.equipment.shield-slam" or "trait.equipment.skewer" or
                "trait.equipment.hamstring" or "trait.equipment.reeling-blow" => childHit == true,
                "trait.equipment.suppressive-shot" => childHit is not null,
                _ => false
            };
            // The owner verifies actual damage applicability, awareness,
            // geometry, choice and nonexecution evidence; hit alone is not
            // a new definition of "damaging hit" or of eligibility.
            if (!potential)
            {
                if (receipt.FollowUp is not null || receipt.NoFollowUp is not null)
                    return Fail("invalid-input", "Unrelated technique follow-up evidence.");
                continue;
            }
            if (receipt.FollowUp is null && receipt.NoFollowUp is null)
                return Fail("incomplete-procedure", "Actual follow-up or verified nonexecution disposition required.");
            if (receipt.NoFollowUp is { } omitted)
            {
                if (receipt.FollowUp is not null || omitted.Child != child ||
                    !Enum.IsDefined(omitted.Disposition) ||
                    omitted.Disposition == NativeEquipmentFollowUpDisposition.Declined && !optional ||
                    !ValidId(omitted.ReceiptId))
                    return Fail("invalid-input", "Exact historical nonexecution disposition required.");
                if (!historical.Add(omitted.ReceiptId))
                    return Fail("duplicate-event", "Nonexecution receipt must be distinct from child history.");
                continue;
            }
            var checkedFollow = ReadCompletedFollowUp(actor, events, opening, activation, receipt,
                optional, historical, lastRevision);
            if (checkedFollow.Status != "resolved")
                return Fail(checkedFollow.Status, "Exact source-specific terminal and closed follow-up required.");
            lastRevision = checkedFollow.Revision;
        }
        return null;
    }

    private (string Status, long Revision) ReadCompletedFollowUp(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeCombatEventOpening parent, NativeEquipmentMasteryUse activation,
        NativeEquipmentCompletedChild receipt, bool optional, HashSet<string> historical, long lastRevision)
    {
        var child = receipt.Child;
        var follow = receipt.FollowUp!;
        NativeEquipmentMasteryUse? use = null;
        NativeCombatEventState? settled = null;
        NativeCombatExecutionEnvelope? envelope = null;
        string? effectId = null;
        if (optional && follow is { Contest: { Status: "ready-for-owner-commit", Envelope: { } e } executed, Timed: null })
        {
            envelope = e;
            if (activation.TraitId == "trait.equipment.skewer" &&
                executed is { Push: null, Redirect: null, Skewer: { Status: "resolved", Contest: { Succeeded: not null } } skewer })
            {
                use = skewer.Use;
                settled = skewer.Events;
            }
            else if (activation.TraitId is "trait.equipment.battery-strike" or "trait.equipment.shield-slam" &&
                executed is { Redirect: null, Skewer: null, Push: { Status: "resolved", Contest: { Succeeded: bool success } } push } &&
                (success ? push.Displacement is { Status: "resolved" } : push.Displacement is null) &&
                (activation.TraitId == "trait.equipment.shield-slam" && success ? push.Prone is { Status: "resolved" } : push.Prone is null))
            {
                use = push.Use;
                settled = push.Events;
            }
        }
        else if (!optional && follow is { Contest: null, Timed: { Status: "resolved", Occurrence: { Use: { } u } effect } timed })
        {
            var expected = activation.TraitId switch
            {
                "trait.equipment.hamstring" => NativeEquipmentMasteryEffect.HalfSpeed,
                "trait.equipment.reeling-blow" => NativeEquipmentMasteryEffect.PreventReactions,
                _ => NativeEquipmentMasteryEffect.NextAttackDisadvantageUntilVoluntaryDeparture
            };
            if (effect.Effect == expected && effect.RecipientId == child.Step.TargetId &&
                effect.Timing is { } timing && timing.ScopeId == actor.EncounterId &&
                timing.SourceId == activation.TraitId && timing.SourceOccurrenceId == u.EventId &&
                timing.ActivationEventId == u.EventId && timing.TargetId == child.Step.TargetId &&
                (expected != NativeEquipmentMasteryEffect.NextAttackDisadvantageUntilVoluntaryDeparture ||
                    ValidId(effect.ReleaseFootprintId)))
            {
                use = u;
                settled = timed.Events;
                effectId = timing.Id;
            }
        }
        if (use is null || use.OperationId == Guid.Empty || use.OperationId == activation.OperationId ||
            use.ParentActivationOperationId != activation.OperationId || use.ConstituentStepIndex != child.StepIndex ||
            use.ActorId != actor.ActorId || use.TraitId != activation.TraitId ||
            use.OriginatingAttackId != child.ChildEventId || use.HoldingId != child.HoldingId ||
            use.HoldingRevision != child.HoldingRevision || use.ProfileId != child.Step.ProfileId ||
            use.OncePerRefresh || use.OptionalAttackRider ||
            settled is null || settled.EncounterId != actor.EncounterId ||
            settled.Revision <= lastRevision || settled.Revision >= events.Revision ||
            settled.Stack is not { Count: >= 3 } || settled.Stack[^1] != follow.ClosedEvent ||
            settled.Stack[^2] != receipt.ClosedEvent || settled.Stack[^3].Opening != parent ||
            follow.ClosedEvent is not { Phase: NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed,
                NeedsReevaluation: false, Opening: { } fo } ||
            fo.ActivityId != use.EventId || fo.ActorId != actor.ActorId || fo.SourceId != activation.TraitId ||
            fo.Kind != NativeCombatEventKind.TriggeredEffect || fo.ParentId != child.ChildEventId ||
            fo.Timing != NativeCombatEventPhase.After || !ValidId(fo.TriggerEvidenceId) ||
            (activation.TraitId == "trait.equipment.suppressive-shot" &&
                fo.TriggerEvidenceId != receipt.ClosedEvent.ResolutionEvidenceId))
            return ("invalid-input", lastRevision);
        if (envelope is { } h &&
            (h.RulesetId != catalog.RulesetId || h.Fingerprint != catalog.Fingerprint ||
             h.EncounterId != actor.EncounterId || h.ActorId != actor.ActorId || h.TargetId != child.Step.TargetId ||
             h.SourceId != activation.TraitId || h.ActivityId != use.EventId || h.OperationId != use.OperationId.ToString("D") ||
             h.NewReceiptIds is not { Count: >= 3 } ||
             h.NewReceiptIds.Distinct(StringComparer.Ordinal).Count() != h.NewReceiptIds.Count ||
             !h.NewReceiptIds.Contains(h.OperationId) || !h.NewReceiptIds.Contains(h.CheckpointId) ||
             !h.NewReceiptIds.Contains(follow.ClosedEvent.ResolutionEvidenceId!)))
            return ("invalid-input", lastRevision);
        var ids = envelope?.NewReceiptIds.ToList() ??
            new List<string> { use.OperationId.ToString("D"), follow.ClosedEvent.ResolutionEvidenceId!, effectId! };
        ids.AddRange(new[] { use.EventId, fo.EvidenceId, follow.CloseCommandId, follow.CloseEvidenceId });
        if (follow.ClosedEvent.ProvisionalEvidenceId is { } roll) ids.Add(roll);
        if (follow.ClosedEvent.ReevaluationEvidenceId is { } reevaluation) ids.Add(reevaluation);
        if (ids.Any(id => !ValidId(id) || !historical.Add(id)))
            return ("duplicate-event", lastRevision);
        return ("resolved", settled.Revision);
    }

}
