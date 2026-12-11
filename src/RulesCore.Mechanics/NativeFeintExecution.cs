using RulesCore.Content;

namespace RulesCore.Mechanics;

// Exact authored opposed skills, not a second physical contest or skill
// training formula. Actual modifiers and all live effects are owner-verified.
internal sealed record NativeFeintChecksRequest(NativeCombatTargetContext Target,
    NativeFeintCommand Attempt, NativeCombatTimedActivityScope DeceptionScope,
    NativeCombatTimedActivityScope InsightScope, NativeCombatTimedCheck Deception,
    NativeCombatTimedCheck Insight, int DeceptionModifier, int InsightModifier,
    string RollReceiptId, NativeCombatEventCommand Checkpoint, long ExpectedTargetRevision);
internal sealed record NativeFeintChecksPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeCombatEventState? Events = null,
    NativeFeintCommand? Attempt = null, NativeCombatTimedCheckResult? Deception = null,
    NativeCombatTimedCheckResult? Insight = null, string? Reason = null);
internal sealed record NativeFeintAttemptExecutionRequest(NativeCombatTargetContext Target,
    NativeFeintCommand Attempt, string HistoricalRollReceiptId, NativeCombatEventCommand Checkpoint);
internal sealed record NativeFeintAttackExecutionRequest(NativeCombatTargetContext Target,
    NativeFeintCommand Consume, NativeCombatTimedRollRequest Roll);
internal sealed record NativeFeintExecutionPlan(string Status, NativeCombatExecutionEnvelope? Envelope = null,
    NativeFeintPlan? Feint = null, NativeCombatEventState? Events = null,
    NativeCombatTimedRollPlan? Roll = null, string? Reason = null);

internal interface INativeFeintExecutionAuthority : INativeFeintAuthority,
    INativeCombatTimedRollAuthority, INativeCombatTargetMappingAuthority
{
    // Verify the actual Deception and Insight checks, applicable governing
    // abilities, skill modifiers, all effects and dice, next logical end,
    // eligible replacement and current actual owner revisions. No spend yet.
    bool AuthorizesChecks(NativeCatalogSnapshot catalog, NativeFeintState feint,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeCombatEventState events,
        long mappingRevision, long deceptionRevision, long insightRevision, NativeFeintChecksRequest request);
    bool CanReceiveChecksAtomically(NativeCatalogSnapshot catalog, NativeFeintState feint,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeCombatEventState events,
        long mappingRevision, long deceptionRevision, long insightRevision,
        NativeFeintChecksRequest request, NativeFeintChecksPlan candidate);

    // Load actual committed opposed checks and verify entitlement to settle
    // them once against the current state. Never reroll a consumed effect.
    NativeFeintChecksPlan? Load(NativeCatalogSnapshot catalog, NativeFeintState feint,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeCombatEventState events,
        NativeFeintAttemptExecutionRequest request);
    bool CanReceiveAttemptAtomically(NativeCatalogSnapshot catalog, NativeFeintState feint,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeCombatEventState events,
        long mappingRevision, NativeFeintAttemptExecutionRequest request, NativeFeintExecutionPlan candidate);

    // Verify actual paid attack, first eligible melee attempt, complete
    // current state and non-replay; atomically receive both the exact
    // consumed grant and historical roll, including a miss or critical roll.
    bool AuthorizesAttack(NativeCatalogSnapshot catalog, NativeFeintState feint,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeCombatEventState events,
        long mappingRevision, long effectRevision, NativeFeintAttackExecutionRequest request);
    bool CanReceiveAttackAtomically(NativeCatalogSnapshot catalog, NativeFeintState feint,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeCombatEventState events,
        long mappingRevision, long effectRevision, NativeFeintAttackExecutionRequest request,
        NativeFeintExecutionPlan candidate);
}

internal static class NativeFeintExecution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeFeintExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
    private static bool Scope(NativeCatalogSnapshot catalog, NativeCombatTimedActivityScope? scope, long revision) =>
        scope is not null && Id(scope.EffectOwnerId) && revision is >= 0 and < long.MaxValue &&
        scope.ExpectedEffectRevision == revision && scope.RulesetId == catalog.RulesetId &&
        scope.Fingerprint == catalog.Fingerprint && scope.Effects is { Count: <= 4096 };
    private static bool Matches(NativeFeintState f, NativeCombatActivityState a, NativeCombatActivityState b,
        NativeFeintCommand cmd) => f.ActorId == a.ActorId && f.EncounterId == a.EncounterId &&
        f.Revision is >= 0 and < long.MaxValue && cmd.TargetId == b.ActorId && a.ActorId != b.ActorId &&
        Id(cmd.EventId) && Id(cmd.SourceId);

    internal static NativeFeintChecksPlan PlanChecks(NativeCatalogSnapshot catalog, NativeFeintState feint,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeCombatEventState events,
        long mappingRevision, long deceptionRevision, long insightRevision, NativeFeintChecksRequest r,
        INativeFeintExecutionAuthority authority)
    {
        static NativeFeintChecksPlan Reject(string status, string reason) => new(status, Reason: reason);
        if (r.Target?.Target is not { Kind: NativeCombatTargetKind.Creature } ||
            r.Attempt is not { Operation: NativeFeintOperation.Attempt, Attempt: { } attempt } command ||
            !Matches(feint, actor, target, command) ||
            !Scope(catalog, r.DeceptionScope, deceptionRevision) || !Scope(catalog, r.InsightScope, insightRevision) ||
            r.Deception is not { Ability: "charisma", ConditionIds: { Count: <= 100 } } ac || ac.ActorId != actor.ActorId ||
            r.Insight is not { Ability: "wisdom", ConditionIds: { Count: <= 100 } } bc || bc.ActorId != target.ActorId ||
            !catalog.TryGetById("skill.deception", out var ds) || ds?.Category != "skill" ||
            !catalog.TryGetById("skill.insight", out var ins) || ins?.Category != "skill" ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Provisional } cp ||
            cp.EncounterId != events.EncounterId || cp.ActivityId != command.EventId ||
            cp.EvidenceId != r.RollReceiptId ||
            new[] { command.EventId, cp.CommandId, r.RollReceiptId, attempt.DeceptionEventId, attempt.InsightEventId }
                .Any(id => !Id(id)) ||
            new[] { command.EventId, cp.CommandId, r.RollReceiptId, attempt.DeceptionEventId, attempt.InsightEventId }
                .Distinct(StringComparer.Ordinal).Count() != 5)
            return Reject("invalid-input", "Exact opposed Feint skill checks and distinct provisional receipts required.");
        if (command.ExpectedRevision != feint.Revision || command.ExpectedActivityRevision != actor.Revision ||
            r.ExpectedTargetRevision != target.Revision || cp.ExpectedRevision != events.Revision ||
            r.DeceptionScope.EffectOwnerId == r.InsightScope.EffectOwnerId && deceptionRevision != insightRevision)
            return Reject("stale-revision", "Current Feint, participant, event or effect revision changed.");
        var mapping = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events, mappingRevision, authority);
        if (mapping is not null) return Reject(mapping, "Exact current mapped participants required.");
        if (events.Stack?.LastOrDefault() is not { } frame || frame.Opening.ActivityId != command.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != command.SourceId ||
            frame.Opening.Kind != NativeCombatEventKind.Activity || frame.Phase != NativeCombatEventPhase.Before)
            return Reject("invalid-timing", "Exact unresolved Feint before its opposed checks required.");
        if (frame.NeedsReevaluation) return Reject("reevaluation-required", "Reevaluate interrupted Feint first.");
        if (NativeFeintResolution.CapabilityFailure(feint, actor, command, authority) is { } access)
            return Reject(access, "Exact acquired Feint capability required before rolling.");
        var fresh = new[] { cp.CommandId, r.RollReceiptId, attempt.DeceptionEventId, attempt.InsightEventId };
        if (fresh.Any(id => id == frame.Opening.EvidenceId || id == attempt.AttackSequenceId ||
            id == frame.ReevaluationEvidenceId || id == frame.Opening.TriggerEvidenceId))
            return Reject("duplicate-event", "New skill receipts must not alias historical evidence.");
        if (!authority.AuthorizesChecks(catalog, feint, actor, target, events, mappingRevision,
            deceptionRevision, insightRevision, r))
            return Reject("unauthorized", "Actual opposed skill evidence and eligibility not verified.");
        var ar = NativeCombatTimedContest.ResolveCheck(catalog, events.EncounterId, attempt.DeceptionEventId,
            r.DeceptionScope, ac, authority);
        if (ar.Result is not { } a) return Reject(ar.Status, ar.Reason ?? "Deception unresolved.");
        var br = NativeCombatTimedContest.ResolveCheck(catalog, events.EncounterId, attempt.InsightEventId,
            r.InsightScope, bc, authority);
        if (br.Result is not { } b) return Reject(br.Status, br.Reason ?? "Insight unresolved.");
        long at = (long)a.NaturalFace + r.DeceptionModifier, bt = (long)b.NaturalFace + r.InsightModifier;
        if (at is < int.MinValue or > int.MaxValue || bt is < int.MinValue or > int.MaxValue ||
            at != attempt.DeceptionTotal || bt != attempt.InsightTotal)
            return Reject("invalid-input", "The proposed totals must match actual selected checks and verified modifiers.");
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } next)
            return Reject(advanced.Status, advanced.Reason ?? "Feint skill checkpoint rejected.");
        bool Changed(NativeCombatTimedCheckResult x) => x.Effects.ConsumedOccurrenceIds!.Count != 0 ||
            x.Effects.ExpiredOccurrenceIds!.Count != 0;
        var revisions = new List<NativeCombatExecutionRevision> {
            new("activity", actor.ActorId, actor.Revision, actor.Revision),
            new("activity", target.ActorId, target.Revision, target.Revision),
            new("feint", actor.ActorId, feint.Revision, feint.Revision),
            new("events", events.EncounterId, events.Revision, next.Revision),
            new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision)
        };
        if (r.DeceptionScope.EffectOwnerId == r.InsightScope.EffectOwnerId)
        {
            if (NativeActiveTraitRollReceiving.ObservedIds(r.DeceptionScope, a.Effects)
                .Intersect(NativeActiveTraitRollReceiving.ObservedIds(r.InsightScope, b.Effects),
                    StringComparer.Ordinal).Any())
                return Reject("invalid-input", "Shared effect owner must have distinct recipient occurrences.");
            revisions.Add(new("timed-effects", r.DeceptionScope.EffectOwnerId, deceptionRevision,
                Changed(a) || Changed(b) ? deceptionRevision + 1 : deceptionRevision));
        }
        else
        {
            revisions.Add(new("timed-effects", r.DeceptionScope.EffectOwnerId, deceptionRevision,
                Changed(a) ? deceptionRevision + 1 : deceptionRevision));
            revisions.Add(new("timed-effects", r.InsightScope.EffectOwnerId, insightRevision,
                Changed(b) ? insightRevision + 1 : insightRevision));
        }
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint, events.EncounterId,
            actor.ActorId, target.ActorId, command.SourceId, command.EventId, r.RollReceiptId, cp.CommandId,
            Array.AsReadOnly(fresh), Array.AsReadOnly(revisions.ToArray()));
        var candidate = new NativeFeintChecksPlan("ready-for-owner-commit", envelope, next, command, a, b);
        return authority.CanReceiveChecksAtomically(catalog, feint, actor, target, events,
            mappingRevision, deceptionRevision, insightRevision, r, candidate) ? candidate :
            Reject("owner-transaction-unavailable", "Both skill rolls and effect uses require atomic receiving.");
    }

    internal static NativeFeintExecutionPlan PlanAttempt(NativeCatalogSnapshot catalog, NativeFeintState feint,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeCombatEventState events,
        long mappingRevision, NativeFeintAttemptExecutionRequest r, INativeFeintExecutionAuthority authority)
    {
        if (r.Target?.Target is not { Kind: NativeCombatTargetKind.Creature } ||
            r.Attempt is not { Operation: NativeFeintOperation.Attempt, Attempt: { } attempt } command ||
            !Matches(feint, actor, target, command) || !Id(r.HistoricalRollReceiptId) ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Resolve, Outcome: NativeCombatEventOutcome.Completed } cp ||
            cp.ActivityId != command.EventId || cp.EncounterId != events.EncounterId ||
            !Id(cp.CommandId) || !Id(cp.EvidenceId))
            return Fail("invalid-input", "Exact Feint attempt and terminal checkpoint required.");
        if (command.ExpectedRevision != feint.Revision || command.ExpectedActivityRevision != actor.Revision ||
            cp.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Current Feint, actor or event changed.");
        var mapping = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events, mappingRevision, authority);
        if (mapping is not null) return Fail(mapping, "Exact current mapped participants required.");
        if (events.Stack?.LastOrDefault() is not { } frame || frame.Opening.ActivityId != command.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != command.SourceId ||
            frame.Opening.Kind != NativeCombatEventKind.Activity || frame.Phase != NativeCombatEventPhase.During ||
            frame.ProvisionalEvidenceId != r.HistoricalRollReceiptId)
            return Fail("invalid-timing", "Actual current opposed skill receipt required.");
        if (frame.NeedsReevaluation) return Fail("reevaluation-required", "Reevaluate interrupted Feint first.");
        if (authority.Load(catalog, feint, actor, target, events, r) is not { Status: "ready-for-owner-commit",
                Envelope: { } h, Events: { } old, Attempt: { } historical } ||
            historical with { ExpectedRevision = command.ExpectedRevision, ExpectedActivityRevision = command.ExpectedActivityRevision } != command ||
            h.RulesetId != catalog.RulesetId || h.Fingerprint != catalog.Fingerprint || h.EncounterId != events.EncounterId ||
            h.ActorId != actor.ActorId || h.TargetId != target.ActorId || h.SourceId != command.SourceId ||
            h.ActivityId != command.EventId || h.OperationId != r.HistoricalRollReceiptId ||
            old.EncounterId != events.EncounterId || old.Revision > events.Revision ||
            old.Stack?.LastOrDefault() is not { } prior || prior.Opening != frame.Opening ||
            prior.Phase != NativeCombatEventPhase.During || prior.ProvisionalEvidenceId != r.HistoricalRollReceiptId ||
            h.NewReceiptIds is not { Count: 4 } ||
            !h.NewReceiptIds.ToHashSet(StringComparer.Ordinal).SetEquals(new[] {
                r.HistoricalRollReceiptId, h.CheckpointId, attempt.DeceptionEventId, attempt.InsightEventId }))
            return Fail("unauthorized", "Actual historical Feint checks not verified.");
        var references = h.NewReceiptIds.ToHashSet(StringComparer.Ordinal);
        references.Add(frame.Opening.EvidenceId);
        references.Add(attempt.AttackSequenceId);
        if (frame.ReevaluationEvidenceId is { } reevaluation) references.Add(reevaluation);
        var fresh = new[] { command.EventId, cp.CommandId, cp.EvidenceId! };
        if (fresh.Distinct(StringComparer.Ordinal).Count() != 3 || fresh.Any(references.Contains))
            return Fail("duplicate-event", "New attempt receipts must not re-claim historical checks.");
        var planned = NativeFeintResolution.Plan(feint, actor, command, authority);
        if (planned.Status != "resolved" || planned.State is not { } next || planned.ActivityState is not { } paid)
            return Fail(planned.Status, planned.Reason ?? "Feint attempt unresolved.");
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } after)
            return Fail(advanced.Status, advanced.Reason ?? "Feint terminal checkpoint rejected.");
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint, events.EncounterId,
            actor.ActorId, target.ActorId, command.SourceId, command.EventId, command.EventId, cp.CommandId,
            Array.AsReadOnly(fresh), Array.AsReadOnly(new NativeCombatExecutionRevision[] {
                new("activity", actor.ActorId, actor.Revision, paid.Revision),
                new("activity", target.ActorId, target.Revision, target.Revision),
                new("feint", actor.ActorId, feint.Revision, next.Revision),
                new("events", events.EncounterId, events.Revision, after.Revision),
                new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision)
            }));
        var candidate = new NativeFeintExecutionPlan("ready-for-owner-commit", envelope, planned, after);
        return authority.CanReceiveAttemptAtomically(catalog, feint, actor, target, events, mappingRevision, r, candidate) ?
            candidate : Fail("owner-transaction-unavailable", "Feint payment, occurrence and event must receive atomically.");
    }

    internal static NativeFeintExecutionPlan PlanAttack(NativeCatalogSnapshot catalog, NativeFeintState feint,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeCombatEventState events,
        long mappingRevision, long effectRevision, NativeFeintAttackExecutionRequest r, INativeFeintExecutionAuthority authority)
    {
        if (r.Target?.Target is not { Kind: NativeCombatTargetKind.Creature } ||
            r.Consume is not { Operation: NativeFeintOperation.Consume, OccurrenceId: { } occurrence } command ||
            !Matches(feint, actor, target, command) || r.Roll is not { Attack: { } attack, Save: null } roll ||
            attack.FeintGrant is not null || attack.AttackerId != actor.ActorId || attack.DefenderId != target.ActorId ||
            attack.EventId != command.AttackEventId || attack.AttackKind != "melee" ||
            attack.AttackerSizeId != r.Target.Actor.SizeId || attack.DefenderSizeId != r.Target.TargetCombatant.SizeId)
            return Fail("invalid-input", "Exact first eligible melee attack and unconsumed Feint required.");
        if (command.ExpectedRevision != feint.Revision || command.ExpectedActivityRevision != actor.Revision)
            return Fail("stale-revision", "Current Feint or activity state changed.");
        var mapping = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events, mappingRevision, authority);
        if (mapping is not null) return Fail(mapping, "Exact current mapped participants required.");
        if (events.Stack?.LastOrDefault() is not { } frame || frame.Opening.ActivityId != attack.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != attack.SourceId ||
            frame.Opening.Kind != NativeCombatEventKind.Activity || frame.Phase != NativeCombatEventPhase.Before)
            return Fail("invalid-timing", "Consume Feint only with the actual first committed attack roll.");
        if (frame.NeedsReevaluation) return Fail("reevaluation-required", "Reevaluate interrupted attack first.");
        if (!authority.AuthorizesAttack(catalog, feint, actor, target, events, mappingRevision, effectRevision, r))
            return Fail("unauthorized", "Actual paid attack and first eligible use not verified.");
        var used = NativeFeintResolution.Plan(feint, actor, command, authority);
        if (used.Status != "resolved" || used.State is not { } next || used.AttackGrant is not { } grant ||
            used.ActivityState != actor)
            return Fail(used.Status, used.Reason ?? "Exact Feint consumption rejected.");
        var staged = NativeCombatTimedRoll.Plan(catalog, actor, events, effectRevision,
            roll with { Attack = attack with { FeintGrant = grant } }, authority);
        if (staged.Status != "ready-for-owner-commit" || staged.Envelope is not { } e || staged.Events is null)
            return Fail(staged.Status, staged.Reason ?? "Actual attack roll rejected.");
        var refs = new HashSet<string>(StringComparer.Ordinal) { occurrence, attack.EventId, frame.Opening.EvidenceId };
        if (frame.Opening.ResourceAuthorizationId is { } resource) refs.Add(resource);
        if (frame.ReevaluationEvidenceId is { } reevaluation) refs.Add(reevaluation);
        var fresh = e.NewReceiptIds.Append(command.EventId).ToArray();
        if (fresh.Any(refs.Contains) || fresh.Distinct(StringComparer.Ordinal).Count() != fresh.Length)
            return Fail("duplicate-event", "Feint consumption and roll must claim distinct new receipts.");
        var envelope = e with { NewReceiptIds = Array.AsReadOnly(fresh),
            Revisions = Array.AsReadOnly(e.Revisions.Concat(new NativeCombatExecutionRevision[] {
                new("activity", target.ActorId, target.Revision, target.Revision),
                new("feint", actor.ActorId, feint.Revision, next.Revision),
                new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision)
            }).ToArray()) };
        var candidate = new NativeFeintExecutionPlan("ready-for-owner-commit", envelope, used, staged.Events, staged);
        return authority.CanReceiveAttackAtomically(catalog, feint, actor, target, events, mappingRevision, effectRevision, r, candidate) ?
            candidate : Fail("owner-transaction-unavailable", "Feint consumption and actual attack roll must receive atomically.");
    }
}
