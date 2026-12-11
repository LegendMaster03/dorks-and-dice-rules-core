using RulesCore.Content;

namespace RulesCore.Mechanics;

// One exact held occurrence; the actual inventory/holding owner verifies
// revision, grip, source eligibility and all condition/posture grants.
// No creature HP, generalized item durability or inferred item custody.
internal sealed record NativeDisarmRollRequest(NativeCombatTargetContext Target,
    NativeEquipmentManeuverRequest Maneuver, NativeDisarmingTargetHolding Holding,
    NativeCombatTimedActivityScope AttackerScope, NativeCombatTimedActivityScope DefenderScope,
    string RollReceiptId, NativeCombatEventCommand Checkpoint, long ExpectedTargetRevision);
internal sealed record NativeDisarmRollPlan(string Status, NativeCombatExecutionEnvelope? Envelope = null,
    NativeCombatEventState? Events = null, NativeEquipmentManeuverRequest? Maneuver = null,
    NativeDisarmingTargetHolding? Holding = null, NativeEquipmentTimedUsePlan? AttackerEffects = null,
    NativeEquipmentTimedUsePlan? DefenderEffects = null, string? Reason = null);
internal sealed record NativeDisarmExecutionRequest(NativeCombatTargetContext Target,
    NativeEquipmentManeuverRequest Maneuver, NativeDisarmingTargetHolding Holding,
    string HistoricalRollReceiptId, NativeCombatEventCommand Checkpoint,
    long ExpectedGrappleRevision, long ExpectedConditionRevision,
    NativeGrappleEquipmentLossRequest? Loss = null);
internal sealed record NativeDisarmExecutionPlan(string Status, NativeCombatExecutionEnvelope? Envelope = null,
    NativeEquipmentManeuverPlan? Maneuver = null, NativeCombatEventState? Events = null,
    NativeDisarmingPossessionReceipt? Possession = null, NativeGrappleEquipmentLossPlan? Loss = null,
    string? Reason = null);

internal interface INativeDisarmExecutionAuthority : INativeEquipmentManeuverAuthority,
    INativeEquipmentTimedUseAuthority, INativeCombatEventAuthority, INativeCombatTargetMappingAuthority,
    INativeGrappleEquipmentAuthority
{
    // Independently verify the exact current holding, selected weapons or
    // unarmed modifiers, complete condition/posture/positional grants on
    // both attacks, actual dice, timed effects, entitlement and non-replay.
    bool AuthorizesRolls(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, long mappingRevision,
        long holdingRevision, long attackerEffectRevision, long defenderEffectRevision, NativeDisarmRollRequest request);
    bool CanReceiveRollsAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, long mappingRevision,
        long holdingRevision, long attackerEffectRevision, long defenderEffectRevision,
        NativeDisarmRollRequest request, NativeDisarmRollPlan candidate);

    // Load the actual committed dice/effect receipts, verify current exact
    // hold and attempt entitlement, and ensure complete consequences,
    // including legal possession/landing and other equipment dependencies.
    NativeDisarmRollPlan? Load(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        NativeCombatEventState events, long mappingRevision, long holdingRevision, NativeDisarmExecutionRequest request);
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        NativeCombatEventState events, long mappingRevision, long holdingRevision,
        NativeDisarmExecutionRequest request, NativeDisarmExecutionPlan candidate);
}

internal static class NativeDisarmExecution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeDisarmExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
    private static bool Scope(NativeCatalogSnapshot catalog, NativeCombatTimedActivityScope? s, long revision) =>
        s is not null && Id(s.EffectOwnerId) && s.RulesetId == catalog.RulesetId && s.Fingerprint == catalog.Fingerprint &&
        revision is >= 0 and < long.MaxValue && s.ExpectedEffectRevision == revision && s.Effects is { Count: <= 4096 };
    private static bool Match(NativeCombatActivityState actor, NativeCombatActivityState target,
        NativeEquipmentManeuverRequest? m, NativeDisarmingTargetHolding? holding) =>
        m is { Kind: NativeEquipmentManeuverKind.Disarm, Defense: { } defense } &&
        holding is not null && Id(holding.ItemOccurrenceId) && holding.Revision is >= 0 and < long.MaxValue &&
        m.EncounterId == actor.EncounterId && target.EncounterId == actor.EncounterId &&
        m.ActorId == actor.ActorId && m.TargetId == target.ActorId && m.ActorId != m.TargetId &&
        m.ItemOccurrenceId == holding.ItemOccurrenceId && holding.HolderId == target.ActorId &&
        m.Grip == holding.Grip && m.TargetIsNaturalOrIntegrated == holding.NaturalOrIntegrated &&
        m.Secured == holding.Secured && Enum.IsDefined(holding.Grip) &&
        Id(m.EventId) && Id(m.SourceId) && Id(m.AttackSequenceId) &&
        NativeEquipmentManeuverResolution.ValidRoll(m.Attack) &&
        NativeEquipmentManeuverResolution.ValidRoll(defense);

    internal static NativeDisarmRollPlan PlanRolls(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, long mappingRevision, long holdingRevision,
        long attackerEffectRevision, long defenderEffectRevision, NativeDisarmRollRequest r, INativeDisarmExecutionAuthority authority)
    {
        static NativeDisarmRollPlan Reject(string status, string reason) => new(status, Reason: reason);
        if (r.Target?.Target is not { Kind: NativeCombatTargetKind.Creature } ||
            !Match(actor, target, r.Maneuver, r.Holding) ||
            !Scope(catalog, r.AttackerScope, attackerEffectRevision) ||
            !Scope(catalog, r.DefenderScope, defenderEffectRevision) ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Provisional } cp ||
            cp.EncounterId != events.EncounterId || cp.ActivityId != r.Maneuver.EventId ||
            cp.EvidenceId != r.RollReceiptId)
            return Reject("invalid-input", "Exact opposed Disarm and current effect scopes required.");
        var m = r.Maneuver;
        var fresh = new[] { m.Attack.EventId, m.Defense!.EventId, r.RollReceiptId, cp.CommandId };
        if (fresh.Any(x => !Id(x) || x == m.EventId) || fresh.Distinct(StringComparer.Ordinal).Count() != 4)
            return Reject("invalid-input", "Distinct opposed roll and checkpoint receipts required.");
        if (holdingRevision != r.Holding.Revision || actor.Revision != m.ExpectedActivityRevision ||
            target.Revision != r.ExpectedTargetRevision || cp.ExpectedRevision != events.Revision ||
            r.AttackerScope.EffectOwnerId == r.DefenderScope.EffectOwnerId && attackerEffectRevision != defenderEffectRevision)
            return Reject("stale-revision", "Current actor, item, event or effect scope changed.");
        var mapped = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events, mappingRevision, authority);
        if (mapped is not null) return Reject(mapped, "Exact mapped participants required.");
        if (events.Stack?.LastOrDefault() is not { } frame || frame.Opening.ActivityId != m.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != m.SourceId ||
            frame.Opening.Kind != NativeCombatEventKind.Activity || frame.Phase != NativeCombatEventPhase.Before)
            return Reject("invalid-timing", "Exact unresolved opposed attack activity required.");
        if (frame.NeedsReevaluation) return Reject("reevaluation-required", "Reevaluate interrupted Disarm first.");
        if (fresh.Any(x => x == frame.Opening.EvidenceId || x == m.AttackSequenceId ||
            x == r.Holding.ItemOccurrenceId || x == frame.ReevaluationEvidenceId))
            return Reject("duplicate-event", "New roll receipt aliases historical evidence.");
        if (r.Holding.NaturalOrIntegrated) return Reject("ineligible", "Ordinary Disarm cannot release natural or integrated weapons.");
        if (r.Holding.Secured) return Reject("adjudication-required", "Resolve the securing mechanism first.");
        if (!authority.AuthorizesRolls(catalog, actor, target, events, mappingRevision, holdingRevision,
            attackerEffectRevision, defenderEffectRevision, r))
            return Reject("unauthorized", "Actual eligible opposed attacks and complete grants not verified.");
        var ae = NativeActiveTraitRollReceiving.Plan(catalog, r.AttackerScope.EffectOwnerId,
            attackerEffectRevision, new(events.EncounterId, m.Attack.EventId, actor.ActorId,
                NativeEquipmentTimedUseKind.Attack, r.AttackerScope.Effects, AttackTargetId: target.ActorId), authority);
        var be = NativeActiveTraitRollReceiving.Plan(catalog, r.DefenderScope.EffectOwnerId,
            defenderEffectRevision, new(events.EncounterId, m.Defense!.EventId, target.ActorId,
                NativeEquipmentTimedUseKind.Attack, r.DefenderScope.Effects, AttackTargetId: actor.ActorId), authority);
        if (ae.Status != "resolved" || ae.ConsumedOccurrenceIds is null || ae.ExpiredOccurrenceIds is null)
            return Reject(ae.Status, ae.Reason ?? "Attacker effect use rejected.");
        if (be.Status != "resolved" || be.ConsumedOccurrenceIds is null || be.ExpiredOccurrenceIds is null)
            return Reject(be.Status, be.Reason ?? "Defender effect use rejected.");
        NativeEquipmentManeuverRoll WithEffects(NativeEquipmentManeuverRoll roll, NativeEquipmentTimedUsePlan e) =>
            roll with { AdvantageGranted = roll.AdvantageGranted || e.Advantage,
                DisadvantageGranted = roll.DisadvantageGranted || e.Disadvantage };
        var retained = m with { Attack = WithEffects(m.Attack, ae), Defense = WithEffects(m.Defense, be) };
        var a = NativeEquipmentManeuverResolution.Roll(retained.Attack);
        var b = NativeEquipmentManeuverResolution.Roll(retained.Defense!,
            m.Grip == NativeHeldItemGrip.TwoHanded, m.Grip == NativeHeldItemGrip.Loose);
        if (a.Status != "resolved" || b.Status != "resolved")
            return Reject(a.Status != "resolved" ? a.Status : b.Status, "Actual opposed attack dice unresolved.");
        // Do not settle a tied or critical contest here. Actual rolls and
        // next-attack effects must survive the later adjudication gate.
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } next)
            return Reject(advanced.Status, advanced.Reason ?? "Opposed attack checkpoint rejected.");
        bool Changed(NativeEquipmentTimedUsePlan e) => e.ConsumedOccurrenceIds!.Count != 0 || e.ExpiredOccurrenceIds!.Count != 0;
        var revisions = new List<NativeCombatExecutionRevision> {
            new("activity", actor.ActorId, actor.Revision, actor.Revision),
            new("activity", target.ActorId, target.Revision, target.Revision),
            new("events", events.EncounterId, events.Revision, next.Revision),
            new("holding", r.Holding.ItemOccurrenceId, holdingRevision, holdingRevision),
            new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision)
        };
        if (r.AttackerScope.EffectOwnerId == r.DefenderScope.EffectOwnerId)
        {
            if (NativeActiveTraitRollReceiving.ObservedIds(r.AttackerScope, ae)
                .Intersect(NativeActiveTraitRollReceiving.ObservedIds(r.DefenderScope, be),
                    StringComparer.Ordinal).Any())
                return Reject("invalid-input", "Distinct recipient occurrences required within the shared effect owner.");
            revisions.Add(new("timed-effects", r.AttackerScope.EffectOwnerId, attackerEffectRevision,
                Changed(ae) || Changed(be) ? attackerEffectRevision + 1 : attackerEffectRevision));
        }
        else
        {
            revisions.Add(new("timed-effects", r.AttackerScope.EffectOwnerId, attackerEffectRevision,
                Changed(ae) ? attackerEffectRevision + 1 : attackerEffectRevision));
            revisions.Add(new("timed-effects", r.DefenderScope.EffectOwnerId, defenderEffectRevision,
                Changed(be) ? defenderEffectRevision + 1 : defenderEffectRevision));
        }
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint, events.EncounterId,
            actor.ActorId, target.ActorId, m.SourceId, m.EventId, r.RollReceiptId, cp.CommandId,
            Array.AsReadOnly(fresh), Array.AsReadOnly(revisions.ToArray()));
        var candidate = new NativeDisarmRollPlan("ready-for-owner-commit", envelope, next, retained, r.Holding, ae, be);
        return authority.CanReceiveRollsAtomically(catalog, actor, target, events, mappingRevision, holdingRevision,
            attackerEffectRevision, defenderEffectRevision, r, candidate) ? candidate :
            Reject("owner-transaction-unavailable", "Opposed attack rolls and timed effects require atomic receiving.");
    }

    internal static NativeDisarmExecutionPlan Plan(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        NativeCombatEventState events, long mappingRevision, long holdingRevision, NativeDisarmExecutionRequest r,
        INativeDisarmExecutionAuthority authority)
    {
        if (r.Target?.Target is not { Kind: NativeCombatTargetKind.Creature } ||
            !Match(actor, target, r.Maneuver, r.Holding) || !Id(r.HistoricalRollReceiptId) ||
            !NativeGrappleResolution.Valid(grapples) || grapples.EncounterId != events.EncounterId ||
            conditions.ScopeId != events.EncounterId || conditions.Revision is < 0 or long.MaxValue ||
            conditions.Roots is null || conditions.Roots.Count > 10000 || conditions.Roots.Any(x => x is null) ||
            conditions.Roots.Distinct().Count() != conditions.Roots.Count ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Resolve, Outcome: NativeCombatEventOutcome.Completed } cp ||
            cp.EncounterId != events.EncounterId || cp.ActivityId != r.Maneuver.EventId ||
            !Id(cp.CommandId) || !Id(cp.EvidenceId))
            return Fail("invalid-input", "Exact current Disarm, relationship roots and terminal checkpoint required.");
        var m = r.Maneuver;
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (actor.Revision != m.ExpectedActivityRevision || holdingRevision != r.Holding.Revision ||
            cp.ExpectedRevision != events.Revision || r.ExpectedGrappleRevision != grapples.Revision ||
            r.ExpectedConditionRevision != conditions.Revision)
            return Fail("stale-revision", "Current activity, holding, relationship, condition or event changed.");
        var mapped = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events, mappingRevision, authority);
        if (mapped is not null) return Fail(mapped, "Exact mapped participants required.");
        if (events.Stack?.LastOrDefault() is not { } frame || frame.Opening.ActivityId != m.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != m.SourceId ||
            frame.Opening.Kind != NativeCombatEventKind.Activity || frame.Phase != NativeCombatEventPhase.During ||
            frame.ProvisionalEvidenceId != r.HistoricalRollReceiptId)
            return Fail("invalid-timing", "Exact current provisional Disarm roll required.");
        if (frame.NeedsReevaluation) return Fail("reevaluation-required", "Reevaluate interrupted Disarm first.");
        if (authority.Load(catalog, actor, target, grapples, conditions, events, mappingRevision, holdingRevision, r)
            is not { Status: "ready-for-owner-commit", Envelope: { } h, Events: { } old,
                Maneuver: { } historical, Holding: { } oldHolding } ||
            oldHolding != r.Holding ||
            historical with { ExpectedActivityRevision = m.ExpectedActivityRevision, Disposition = m.Disposition,
                CanTakePossession = m.CanTakePossession } != m ||
            h.RulesetId != catalog.RulesetId || h.Fingerprint != catalog.Fingerprint || h.EncounterId != events.EncounterId ||
            h.ActorId != actor.ActorId || h.TargetId != target.ActorId || h.SourceId != m.SourceId ||
            h.ActivityId != m.EventId || h.OperationId != r.HistoricalRollReceiptId ||
            old.EncounterId != events.EncounterId || old.Revision > events.Revision ||
            old.Stack?.LastOrDefault() is not { } prior || prior.Opening != frame.Opening ||
            prior.Phase != NativeCombatEventPhase.During || prior.ProvisionalEvidenceId != r.HistoricalRollReceiptId ||
            h.NewReceiptIds is not { Count: 4 } || !h.NewReceiptIds.ToHashSet(StringComparer.Ordinal).SetEquals(
                new[] { m.Attack.EventId, m.Defense!.EventId, r.HistoricalRollReceiptId, h.CheckpointId }))
            return Fail("unauthorized", "Actual historical opposed attack receipt unavailable.");
        var planned = NativeEquipmentManeuverResolution.Plan(actor, m, authority);
        if (planned.Status != "resolved" || planned.ActivityState is not { } paid || planned.Succeeded is null)
            return Fail(planned.Status, planned.Reason ?? "Disarm attempt unresolved.");
        if ((planned.Possession is not null) != (r.Loss is not null))
            return Fail("invalid-input", "Receive exactly the successful item possession transition.");
        var refs = h.NewReceiptIds.ToHashSet(StringComparer.Ordinal);
        refs.UnionWith(new[] { frame.Opening.EvidenceId, m.AttackSequenceId, m.ItemOccurrenceId });
        refs.UnionWith(grapples.Holds.Select(x => x.Id));
        if (frame.ReevaluationEvidenceId is { } reevaluation) refs.Add(reevaluation);
        var fresh = new List<string> { m.EventId, cp.CommandId, cp.EvidenceId! };
        NativeGrappleEquipmentLossPlan? loss = null;
        NativeDisarmingPossessionReceipt? possession = null;
        if (planned.Possession is { } change && r.Loss is { } transition)
        {
            if (transition.EncounterId != events.EncounterId || transition.SourceId != m.SourceId ||
                transition.ExpectedGrappleRevision != grapples.Revision ||
                transition.ExpectedConditionRevision != conditions.Revision ||
                transition.Before is not { } before || transition.After is not { } after ||
                before.HoldingId != m.ItemOccurrenceId || before.Revision != holdingRevision ||
                before.HolderId != target.ActorId || before.HandIds is not { Count: > 0 } ||
                after.HoldingId != before.HoldingId || after.Revision != holdingRevision + 1 ||
                after.HolderId != change.NewHolderId ||
                (change.NewHolderId is null ? after.HandIds is not { Count: 0 } : after.HandIds is not { Count: > 0 }))
                return Fail("invalid-input", "Exact current held occurrence and authorized custody transition required.");
            fresh.Add(transition.EventId);
            if (transition.BreakEventId is { } br) fresh.Add(br);
            if (transition.ConditionEventId is { } cr) fresh.Add(cr);
            if (fresh.Any(x => !Id(x) || refs.Contains(x)) || fresh.Distinct(StringComparer.Ordinal).Count() != fresh.Count)
                return Fail("duplicate-event", "Disarm receipts must be distinct from historical evidence.");
            loss = NativeGrappleEquipmentSettlement.PlanLoss(catalog, grapples, conditions, target, transition, authority);
            if (loss.Status != "resolved" || loss.Grapples is null)
                return Fail(loss.Status, loss.Reason ?? "Dependent equipment hold break rejected.");
            possession = new(transition.EventId, holdingRevision, change);
        }
        if (fresh.Any(x => !Id(x) || refs.Contains(x)) || fresh.Distinct(StringComparer.Ordinal).Count() != fresh.Count)
            return Fail("duplicate-event", "Disarm receipts must be distinct from historical evidence.");
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } next)
            return Fail(advanced.Status, advanced.Reason ?? "Disarm terminal event rejected.");
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint, events.EncounterId,
            actor.ActorId, target.ActorId, m.SourceId, m.EventId, m.EventId, cp.CommandId,
            Array.AsReadOnly(fresh.ToArray()), Array.AsReadOnly(new NativeCombatExecutionRevision[] {
                new("activity", actor.ActorId, actor.Revision, paid.Revision),
                new("activity", target.ActorId, target.Revision, target.Revision),
                new("events", events.EncounterId, events.Revision, next.Revision),
                new("holding", r.Holding.ItemOccurrenceId, holdingRevision, holdingRevision + (possession is null ? 0 : 1)),
                new("grapples", grapples.EncounterId, grapples.Revision, loss?.Grapples?.Revision ?? grapples.Revision),
                new("conditions", conditions.ScopeId, conditions.Revision, loss?.Conditions?.Snapshot?.Revision ?? conditions.Revision),
                new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision)
            }));
        var candidate = new NativeDisarmExecutionPlan("ready-for-owner-commit", envelope, planned, next, possession, loss);
        return authority.CanReceiveAtomically(catalog, actor, target, grapples, conditions, events, mappingRevision,
            holdingRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Exact custody, dependent hold, attempt payment and event require atomic receiving.");
    }
}
