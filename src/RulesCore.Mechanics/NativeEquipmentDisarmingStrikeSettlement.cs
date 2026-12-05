using RulesCore.Content;

namespace RulesCore.Mechanics;

// Exact receiver-owned held occurrence, not a whole inventory stack.
// Grip, securing and physical availability are verified by the owner.
internal sealed record NativeDisarmingTargetHolding(string ItemOccurrenceId, string HolderId,
    long Revision, NativeHeldItemGrip Grip, bool NaturalOrIntegrated = false, bool Secured = false);
internal sealed record NativeDisarmingStrikeRequest(NativeEquipmentMasteryContext Context,
    NativeStandardEquipmentAttackRequest Source, long ExpectedActivityRevision,
    NativeVerifiedDamageRequest OriginatingDamage, NativeCombatHealthSettlementPlan SettledDamage,
    NativeCombatEventCommand Resolution, NativeDisarmingTargetHolding TargetHolding,
    NativeEquipmentManeuverRoll Defense, NativeDisarmDisposition? Disposition = null,
    string? PossessionEventId = null);
internal sealed record NativeDisarmingPossessionReceipt(string EventId, long ExpectedHoldingRevision,
    NativeItemPossessionHandoff Change);
internal interface INativeDisarmingStrikeAuthority : INativeCombatEventAuthority
{
    // Verify the actual committed damaging hit and historical attack total,
    // selected face and source (not a candidate supplied by the client),
    // exact current target holding/revision, reach and grip, defender dice
    // and modifiers, complete actor-wide mastery history, all dependent
    // inventory/equipment/limb/hold consequences and non-replay.
    // Commit use, event and exact possession handoff together, even on
    // failed contest; do not repeat the attack, damage or its payment.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeDisarmingStrikeRequest request);
}
internal sealed record NativeDisarmingStrikePlan(string Status,
    NativeEquipmentMasteryUse? Use = null, NativeCombatEventState? Events = null,
    NativeEquipmentManeuverPlan? Contest = null, NativeDisarmingPossessionReceipt? Possession = null,
    string? Reason = null);

public sealed partial class NativeEquipmentQualifications
{
    internal NativeDisarmingStrikePlan PlanDisarmingStrike(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeDisarmingStrikeRequest request,
        INativeDisarmingStrikeAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeDisarmingStrikePlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.disarming-strike";
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            r.Context is not { Phase: NativeEquipmentMasteryPhase.SettledDamagingHit } context ||
            context.ActorId != actor.ActorId || context.TargetId == actor.ActorId ||
            r.Source is null || r.Source.DistanceFeet is null ||
            r.OriginatingDamage is not { Origin: NativeDamageOriginKind.Attack, Attack: { } attack } damage ||
            r.SettledDamage is not { Status: "resolved", Damage: { Status: "resolved",
                Attack: { Attack: { Hit: true, AttackTotal: int total, NaturalDie: int face } },
                Health: { State: { } }, Mitigation: { FinalDamage: int } } } ||
            damage.AttackDisposition is not (NativeDamageAttackDisposition.OrdinaryHit or NativeDamageAttackDisposition.ResolvedCriticalHit) ||
            attack.EncounterId != actor.EncounterId || damage.EncounterId != actor.EncounterId ||
            attack.AttackerId != actor.ActorId || attack.EventId != context.OriginatingAttackId ||
            attack.DefenderId != context.TargetId || damage.TargetId != context.TargetId ||
            damage.SourceId != attack.SourceId || attack.Training?.Kind != NativeCombatAttackSourceKind.Weapon ||
            attack.AttackKind != "melee" ||
            r.TargetHolding is not { } target || !ValidId(target.ItemOccurrenceId) ||
            target.ItemOccurrenceId != context.EligibleHeldTargetItemId || target.HolderId != context.TargetId ||
            target.Revision is < 0 or long.MaxValue || !Enum.IsDefined(target.Grip) ||
            r.Defense is not { } defense || !ValidId(defense.EventId) ||
            r.Disposition is not (null or NativeDisarmDisposition.Drop) ||
            !ValidId(context.EventId) || !ValidId(attack.EventId) || !ValidId(damage.EventId) ||
            r.Resolution is not { } checkpoint || checkpoint.EncounterId != actor.EncounterId ||
            checkpoint.ActivityId != context.EventId || checkpoint.Operation != NativeCombatEventOperation.Resolve ||
            checkpoint.Outcome != NativeCombatEventOutcome.Completed || !ValidId(checkpoint.CommandId))
            return Fail("invalid-input", "Exact committed weapon hit, target holding and defender roll required.");
        if (attack.RulesetId != catalog.RulesetId || attack.Fingerprint != catalog.Fingerprint ||
            damage.RulesetId != catalog.RulesetId || damage.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != checkpoint.ExpectedRevision)
            return Fail("stale-revision", "Current activity or event state changed.");
        if (events.Stack is not { Count: >= 2 } ||
            events.Stack[^2] is not { Phase: NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed } parent ||
            parent.Opening.ActivityId != attack.EventId || parent.Opening.ActorId != actor.ActorId ||
            parent.Opening.SourceId != attack.SourceId ||
            events.Stack[^1] is not { } frame || frame.Opening.ActivityId != context.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != trait ||
            frame.Opening.Kind != NativeCombatEventKind.TriggeredEffect ||
            frame.Opening.ParentId != attack.EventId || frame.Opening.Timing != NativeCombatEventPhase.After ||
            frame.Opening.TriggerEvidenceId != damage.EventId || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact triggered rider must follow its completed damaging attack.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted rider first.");
        var receipts = new HashSet<string>(StringComparer.Ordinal);
        if (new[] { attack.EventId, damage.EventId, context.EventId, defense.EventId, checkpoint.CommandId }
                .Any(x => !receipts.Add(x)) ||
            r.PossessionEventId is not null && (!ValidId(r.PossessionEventId) || !receipts.Add(r.PossessionEventId)))
            return Fail("invalid-input", "Attack, damage, rider, defense and possession receipts must be distinct.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, r))
            return Fail("unauthorized", "Actual committed hit, exact holding and complete consequences not verified.");
        var staged = StageMastery(projection, item, r.Source, trait, context);
        if (staged.Status != "staged" || staged.Use is not { } use)
            return Fail(staged.Status, "Disarming Strike use rejected.");
        if (staged.Effect != NativeEquipmentMasteryEffect.DisarmContest ||
            staged.TargetId != target.HolderId || staged.TargetItemId != target.ItemOccurrenceId)
            return Fail("invalid-input", "Exact eligible held item required.");
        if (target.NaturalOrIntegrated)
            return Fail("ineligible", "Ordinary Disarm does not release natural or integrated components.");
        if (target.Secured)
            return Fail("adjudication-required", "Resolve securing mechanism first.");
        var opposed = NativeEquipmentManeuverResolution.ResolveDisarmComparison(actor.ActorId,
            target.HolderId, target.ItemOccurrenceId, total, face, attack.CriticalThreatMinimum,
            defense, target.Grip, false, false, r.Disposition);
        if (opposed.Status != "resolved" || opposed.Succeeded is null)
            return Fail(opposed.Status, opposed.Reason ?? "Opposed Disarm unresolved.");
        if ((opposed.Possession is not null) != (r.PossessionEventId is not null))
            return Fail("invalid-input", "Receive exactly the successful possession change.");
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Rider completion rejected.");
        return new("resolved", use, advanced.State, opposed, opposed.Possession is { } change
            ? new(r.PossessionEventId!, target.Revision, change) : null);
    }
}
