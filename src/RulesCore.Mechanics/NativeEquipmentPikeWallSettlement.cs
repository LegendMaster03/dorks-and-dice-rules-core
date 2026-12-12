using RulesCore.Content;

namespace RulesCore.Mechanics;

// Initial receiving path: the exact committed Constant Vigilance attack.
// Other authored entry grants need equivalent source-specific evidence,
// not a caller's assertion that a hit occurred.
internal sealed record NativePikeWallRequest(NativeConstantVigilanceReceipt Entry,
    NativeMovementAttackSettlementRequest Attack, NativeMovementAttackSettlementPlan SettledAttack,
    NativeEquipmentOperationalContext Context, NativeStandardEquipmentAttackRequest Source,
    NativeGrappleEquipmentUse Occupation, long ExpectedReactorRevision, long ExpectedMoverRevision,
    long ExpectedBraceRevision, NativeCombatEventCommand Resolution, NativePhysicalContestRequest Contest,
    bool VerifiedSizeException = false, string? EffectOccurrenceId = null, decimal ActivatedAtSeconds = 0,
    NativeEffectBoundary? Deadline = null);
internal sealed record NativePikeWallPlan(string Status, NativeCombatEventState? Events = null,
    NativeEquipmentMasteryUse? Use = null, NativePhysicalContestResult? Contest = null,
    NativeEquipmentTimedOccurrence? Occurrence = null, string? Reason = null);
internal interface INativePikeWallAuthority : INativeGrappleEquipmentAuthority,
    INativeCombatEventAuthority, INativePhysicalContestAuthority
{
    // Verify the actual committed entry attack and hit, actual current
    // weapon, adjacent eligible braced ally and current live Brace, ordinary
    // displacement contest eligibility, complete history, exact logical
    // target turn boundary, clock and all receipt identities.
    // Commit use, event and optional effect together; no resource payment
    // or displacement. No inferred attack or automatic movement halt.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState mover,
        NativeCombatActivityState reactor, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeGrappleState grapples, NativeBraceState brace, NativePikeWallRequest request);
}

internal sealed record NativePikeWallExecutionRequest(NativePikeWallRequest Wall,
    NativeCombatTargetContext Target, string HistoricalRollReceiptId, string EffectOwnerId,
    long ExpectedEffectRevision);
internal sealed record NativePikeWallExecutionPlan(string Status, NativeCombatExecutionEnvelope? Envelope = null,
    NativePikeWallPlan? Wall = null, string? Reason = null);
internal interface INativePikeWallExecutionAuthority : INativePikeWallAuthority, INativeCombatTargetMappingAuthority
{
    // Load the actual already committed opposed check and effect receipts.
    NativeCombatTimedContestPlan? Load(NativeCatalogSnapshot catalog, NativeCombatActivityState mover,
        NativeCombatActivityState reactor, NativeCombatEventState events, NativePikeWallExecutionRequest request);
    // Verify actual formation and committed entry hit, complete current effect
    // owner and all roots/receipt claims. No write or additional payment here.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState mover,
        NativeCombatActivityState reactor, NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, NativeBraceState brace,
        long mappingRevision, long effectRevision, NativePikeWallExecutionRequest request,
        NativePikeWallExecutionPlan candidate);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativePikeWallExecutionPlan PlanPikeWallExecution(NativeCombatActivityState mover,
        NativeCombatActivityState reactor, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeGrappleState grapples, NativeBraceState brace, long mappingRevision, long effectRevision,
        NativePikeWallExecutionRequest request, INativePikeWallExecutionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativePikeWallExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.pike-wall";
        var r = request;
        if (r.Wall is not { Context: { } context, Resolution: { } cp, Contest: { Initiator: { } a, Opponent: { } b } contest } wall ||
            r.Target is not { Target: { Kind: NativeCombatTargetKind.Creature } binding,
                Actor: { } actorBinding, TargetCombatant: { } targetBinding } ||
            binding.TargetId != mover.ActorId || a.ActorId != reactor.ActorId || b.ActorId != mover.ActorId ||
            a.SizeId != actorBinding.SizeId || b.SizeId != targetBinding.SizeId ||
            !ValidId(r.HistoricalRollReceiptId) || !ValidId(r.EffectOwnerId) || !ValidId(cp.CommandId) ||
            !ValidId(cp.EvidenceId) || effectRevision is < 0 or long.MaxValue)
            return Fail("invalid-input", "Exact mapped Pike Wall participants and effect owner required.");
        if (r.ExpectedEffectRevision != effectRevision || cp.ExpectedRevision != events.Revision ||
            wall.ExpectedReactorRevision != reactor.Revision || wall.ExpectedMoverRevision != mover.Revision ||
            wall.ExpectedBraceRevision != brace.Revision)
            return Fail("stale-revision", "Current activity, event, formation or effect owner changed.");
        var mapped = NativeCombatTargetExecution.Validate(catalog, r.Target, reactor, mover, events, mappingRevision, authority);
        if (mapped is not null) return Fail(mapped, "Exact mapped formation participants required.");
        if (events.Stack?.LastOrDefault() is not { } frame || frame.Opening.ActivityId != context.EventId ||
            frame.Opening.ActorId != reactor.ActorId || frame.Opening.SourceId != trait ||
            frame.Opening.Kind != NativeCombatEventKind.TriggeredEffect || frame.Phase != NativeCombatEventPhase.During ||
            frame.ProvisionalEvidenceId != r.HistoricalRollReceiptId)
            return Fail("invalid-timing", "Actual provisional formation contest required.");
        if (frame.NeedsReevaluation) return Fail("reevaluation-required", "Reevaluate interrupted formation follow-up first.");
        var history = authority.Load(catalog, mover, reactor, events, r);
        if (history is null) return Fail("unauthorized", "Actual committed formation contest unavailable.");
        var verified = NativeHistoricalManeuverRolls.Read(catalog, reactor, mover, events, frame,
            context.EventId, trait, actorBinding.SizeId, targetBinding.SizeId, r.HistoricalRollReceiptId,
            null, contest, null, false, new(Contest: history));
        if (verified.Status != "resolved" || verified.Receipts is not { } historical)
            return Fail(verified.Status, verified.Reason ?? "Historical formation contest rejected.");
        var planned = PlanPikeWall(mover, reactor, events, projection, item, grapples, brace, wall, authority);
        if (planned.Status != "resolved" || planned.Events is not { } next || planned.Use is not { } use ||
            planned.Contest?.Succeeded is null)
            return Fail(planned.Status == "resolved" ? "invalid-input" : planned.Status, planned.Reason ?? "Formation follow-up rejected.");
        void Reference(string? id) { if (id is not null) historical.Add(id); }
        Reference(item.HoldingId);
        Reference(wall.Entry.Use.OperationId.ToString("D"));
        Reference(wall.Entry.AttackEventId);
        Reference(wall.Attack.Damage?.Damage.EventId);
        foreach (var current in events.Stack)
        {
            Reference(current.Opening.ActivityId);
            Reference(current.Opening.EvidenceId);
            Reference(current.Opening.TriggerEvidenceId);
            Reference(current.Opening.ResourceAuthorizationId);
            Reference(current.ProvisionalEvidenceId);
            Reference(current.ResolutionEvidenceId);
            Reference(current.ReevaluationEvidenceId);
        }
        historical.UnionWith(grapples.Holds.Select(x => x.Id));
        var fresh = new List<string> { use.OperationId.ToString("D"), cp.CommandId, cp.EvidenceId! };
        if (planned.Occurrence is { } occurrence) fresh.Add(occurrence.Timing.Id);
        if (fresh.Any(x => !ValidId(x) || historical.Contains(x)) ||
            fresh.Distinct(StringComparer.Ordinal).Count() != fresh.Count)
            return Fail("duplicate-event", "New formation receipts must be distinct from historical evidence.");
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            events.EncounterId, reactor.ActorId, mover.ActorId, trait, context.EventId,
            use.OperationId.ToString("D"), cp.CommandId, Array.AsReadOnly(fresh.ToArray()),
            Array.AsReadOnly(new NativeCombatExecutionRevision[] {
                new("activity", reactor.ActorId, reactor.Revision, reactor.Revision),
                new("activity", mover.ActorId, mover.Revision, mover.Revision),
                new("events", events.EncounterId, events.Revision, next.Revision),
                new("equipment-holding", item.HoldingId, item.Revision, item.Revision),
                new("grapples", grapples.EncounterId, grapples.Revision, grapples.Revision),
                new("brace", reactor.ActorId, brace.Revision, brace.Revision),
                new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision),
                new("timed-effects", r.EffectOwnerId, effectRevision, effectRevision + (planned.Occurrence is null ? 0 : 1))
            }));
        var candidate = new NativePikeWallExecutionPlan("ready-for-owner-commit", envelope, planned);
        return authority.CanReceiveAtomically(catalog, mover, reactor, events, projection, item, grapples,
            brace, mappingRevision, effectRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Formation use, movement restriction and event require atomic receiving.");
    }

    internal NativePikeWallPlan PlanPikeWall(NativeCombatActivityState mover,
        NativeCombatActivityState reactor, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeGrappleState grapples, NativeBraceState brace, NativePikeWallRequest request,
        INativePikeWallAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(mover);
        ArgumentNullException.ThrowIfNull(reactor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(brace);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativePikeWallPlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.pike-wall";
        var r = request;
        if (!NativeCombatActivityResolution.Valid(mover) || !NativeCombatActivityResolution.Valid(reactor) ||
            !NativeBraceResolution.Valid(brace) || !NativeGrappleResolution.Valid(grapples) ||
            mover.EncounterId != reactor.EncounterId || events.EncounterId != reactor.EncounterId ||
            grapples.EncounterId != reactor.EncounterId || brace.EncounterId != reactor.EncounterId ||
            brace.ActorId != reactor.ActorId || mover.Budget.PolicyId != reactor.Budget.PolicyId ||
            !mover.Budget.OnTurn || !ValidId(mover.TurnId) ||
            r.Entry is not { Attack: { } grant, Use: { } entryUse, Source: { } declared } entry ||
            grant.SourceId != "trait.equipment.constant-vigilance" ||
            entryUse.TraitId != grant.SourceId || entryUse.ActorId != reactor.ActorId ||
            entryUse.EventId != grant.ReactionEventId || entryUse.OriginatingAttackId != entry.AttackEventId ||
            grant.EncounterId != reactor.EncounterId || grant.ReactorId != reactor.ActorId ||
            grant.TargetId != mover.ActorId || entryUse.HoldingId != item.HoldingId ||
            entryUse.HoldingRevision != item.Revision ||
            r.Attack is not { Attack: { } attack } original || original.Grant != grant ||
            attack.EncounterId != reactor.EncounterId || attack.EventId != entry.AttackEventId ||
            attack.AttackerId != reactor.ActorId || attack.DefenderId != mover.ActorId ||
            attack.SourceId != grant.SourceId || attack.AttackKind != "melee" ||
            attack.Training is not { Kind: NativeCombatAttackSourceKind.Weapon } ||
            r.SettledAttack is not { Status: "resolved", ConsumedGrant: { } consumed,
                Attack: { Attack: { Hit: true } }, Events: { } settledEvents } || consumed != grant ||
            settledEvents.EncounterId != events.EncounterId ||
            settledEvents.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.After,
                Outcome: NativeCombatEventOutcome.Completed } hitFrame ||
            hitFrame.Opening.ActivityId != entry.AttackEventId || hitFrame.Opening.ActorId != reactor.ActorId ||
            hitFrame.Opening.SourceId != grant.SourceId ||
            r.Context is not { Window: NativeEquipmentOperationalWindow.MovementEntryAttackSettled,
                ActualMovementEntryVerified: true, AuthorizedEntryReactionHitVerified: true,
                BraceAndAdjacentBracedAllyVerified: true } context ||
            context.ActorId != reactor.ActorId || context.TargetId != mover.ActorId ||
            context.AttackEventId != entry.AttackEventId ||
            r.Source is not { DistanceFeet: >= 0 } source ||
            (source with { DistanceFeet = declared.DistanceFeet }) != declared ||
            !EntryOccupation(r.Occupation, reactor, item, source, context.EventId) ||
            r.Resolution is not { Operation: NativeCombatEventOperation.Resolve,
                Outcome: NativeCombatEventOutcome.Completed } checkpoint ||
            checkpoint.EncounterId != reactor.EncounterId || checkpoint.ActivityId != context.EventId ||
            r.Contest is not { Kind: NativePhysicalContestKind.Shove } contest ||
            contest.EncounterId != reactor.EncounterId || contest.SourceId != trait ||
            contest.Initiator?.ActorId != reactor.ActorId || contest.Opponent?.ActorId != mover.ActorId)
            return Fail("invalid-input", "Exact committed entry hit, live formation and ordinary displacement contest required.");
        if (attack.RulesetId != catalog.RulesetId || attack.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (reactor.Revision != r.ExpectedReactorRevision || mover.Revision != r.ExpectedMoverRevision ||
            brace.Revision != r.ExpectedBraceRevision || checkpoint.ExpectedRevision != events.Revision ||
            r.Occupation.ExpectedGrappleRevision != grapples.Revision)
            return Fail("stale-revision", "Current activity, event or formation state changed.");
        if (brace.Occurrence is null)
            return Fail("ineligible", "Actual live Brace required.");
        if (events.Stack is not { Count: >= 4 } ||
            events.Stack[^4] is not { Phase: NativeCombatEventPhase.Before } movement ||
            movement.Opening.ActivityId != grant.MovementEventId || movement.Opening.ActorId != mover.ActorId ||
            events.Stack[^3] is not { Phase: NativeCombatEventPhase.During } reaction ||
            reaction.Opening.ActivityId != grant.ReactionEventId || reaction.Opening.ActorId != reactor.ActorId ||
            reaction.Opening.SourceId != grant.SourceId || reaction.Opening.EvidenceId != grant.CheckpointId ||
            events.Stack[^2] != hitFrame ||
            events.Stack[^1] is not { } frame || frame.Opening.ActivityId != context.EventId ||
            frame.Opening.ActorId != reactor.ActorId || frame.Opening.SourceId != trait ||
            frame.Opening.Kind != NativeCombatEventKind.TriggeredEffect ||
            frame.Opening.ParentId != attack.EventId || frame.Opening.Timing != NativeCombatEventPhase.After ||
            frame.Opening.TriggerEvidenceId != hitFrame.ResolutionEvidenceId || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact post-hit formation follow-up required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted follow-up first.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (new[] { grant.MovementEventId, grant.ReactionEventId, attack.EventId, context.EventId,
                checkpoint.CommandId, contest.EventId }.Any(x => !ValidId(x) || !ids.Add(x)) ||
            r.EffectOccurrenceId is not null && (!ValidId(r.EffectOccurrenceId) || !ids.Add(r.EffectOccurrenceId)))
            return Fail("invalid-input", "Distinct attack, follow-up, contest and occurrence receipts required.");
        if (!authority.Authorizes(catalog, mover, reactor, events, projection, item, grapples, brace, r))
            return Fail("unauthorized", "Actual entry hit, formation and complete consequences not verified.");
        var staged = StageOperationalMastery(projection, item, source, trait, context);
        if (staged.Status != "staged" || staged.Use is not { } use)
            return Fail(staged.Status, "Pike Wall entitlement unavailable.");
        if (staged.Effect != NativeEquipmentOperationalEffect.MovementStopContest ||
            staged.TargetId != mover.ActorId || staged.RequiredActivity is not null ||
            staged.AttackEventId != attack.EventId || staged.ProfileId != entry.ProfileId)
            return Fail("invalid-input", "Exact authored movement stop required.");
        var selected = ResolveVerifiedItemAttackProfile(projection, item, source);
        if (selected.Status != "resolved" || selected.Profile is not { } profile)
            return Fail(selected.Status, "Current melee source unavailable.");
        if (!SupportedOrdinaryMeleeSource(source, profile) || profile.ProfileId != entry.ProfileId ||
            profile.Defense != entry.Defense || profile.DamageType != entry.DamageType)
            return Fail("ineligible", "Exact eligible source required.");
        var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, r.Occupation, authority);
        if (available.Status != "resolved")
            return Fail(available.Status, available.Reason ?? "Required equipment or limbs unavailable.");
        var size = NativeSpatialResolution.ManeuverSize(NativeSpatialManeuver.Shove,
            contest.Initiator.SizeId, contest.Opponent.SizeId, r.VerifiedSizeException);
        if (size.Status != "resolved" || size.Eligible != true)
            return Fail(size.Status == "resolved" ? "ineligible" : size.Status, size.Reason ?? "Contest size eligibility failed.");
        var rolled = NativePhysicalContests.Resolve(contest, authority);
        if (rolled.Status != "resolved" || rolled.Succeeded is not bool success)
            return Fail(rolled.Status, rolled.Reason ?? "Contest unresolved.");
        if (success ? r.EffectOccurrenceId is null || r.ActivatedAtSeconds < 0 ||
                r.Deadline != new NativeEffectBoundary(mover.ActorId, mover.TurnId!, NativeEffectBoundaryPhase.End)
            : r.EffectOccurrenceId is not null || r.Deadline is not null || r.ActivatedAtSeconds != 0)
            return Fail("invalid-input", "Only a successful contest creates an effect through the target's current logical End.");
        NativeEquipmentTimedOccurrence? occurrence = null;
        if (success)
        {
            if (NativeTraitActivityDefenseEffects.Restriction(catalog, trait) != NativeEquipmentTimedUseKind.VoluntaryMovement)
                return Fail("mastery-effect-unresolved", "Current canonical activity restriction required.");
            var timing = new NativeEffectTimingOccurrence(r.EffectOccurrenceId!, reactor.EncounterId, trait,
                use.EventId, mover.ActorId, use.EventId, r.ActivatedAtSeconds,
                [new("mastery-deadline", NativeEffectCriterionKind.TurnBoundary, Boundary: r.Deadline)]);
            occurrence = new(use, NativeEquipmentMasteryEffect.PreventVoluntaryMovement, mover.ActorId, null, null, timing);
        }
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Follow-up completion rejected.");
        return new("resolved", advanced.State, use, rolled, occurrence);
    }
}

// A movement owner uses this scoped guard before spending voluntary
// movement. Other causes remain separate procedures, never Speed zero.
internal sealed record NativeEquipmentMovementUseRequest(NativeCombatMovementCause Cause,
    NativeEquipmentTimedUseRequest Effects);
internal interface INativeEquipmentMovementUseAuthority : INativeEquipmentTimedUseAuthority
{
    bool Authorizes(NativeEquipmentMovementUseRequest request);
}
internal static class NativeEquipmentMovementUse
{
    internal static NativeEquipmentTimedUsePlan Plan(NativeEquipmentMovementUseRequest request,
        INativeEquipmentMovementUseAuthority authority, RulesCore.Content.NativeCatalogSnapshot? catalog = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        if (!Enum.IsDefined(request.Cause) || request.Effects is not { Kind: NativeEquipmentTimedUseKind.VoluntaryMovement })
            return new("invalid-input", Reason: "Exact movement cause and scoped effect query required.");
        if (!authority.Authorizes(request))
            return new("unauthorized", Reason: "Actual movement cause and complete applicable effects not verified.");
        var effects = NativeEquipmentTimedUse.Plan(request.Effects, authority, catalog);
        if (effects.Status != "resolved") return effects;
        return effects with { VoluntaryMovementPrevented = request.Cause == NativeCombatMovementCause.OwnMovementOrAction &&
            effects.VoluntaryMovementPrevented };
    }
}
