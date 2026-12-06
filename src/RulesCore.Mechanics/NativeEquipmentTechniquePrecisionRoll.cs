using RulesCore.Content;

namespace RulesCore.Mechanics;

// The technique parent has already paid. This adapter receives only the
// selected constituent's exact scoped eligibility and actual roll.
internal sealed record NativeEquipmentTechniquePrecisionRollRequest(
    NativeCombatTargetContext Target, long ExpectedTargetRevision,
    NativeEquipmentTechniqueCommitmentPlan Commitment, NativeEquipmentTechniqueChild Child,
    IReadOnlyList<string> SettledChildEventIds, NativeManeuverPrecisionSource Source,
    NativeCombatTimedRollRequest Roll, NativeEquipmentTechniquePrefix? Prefix = null);
internal sealed record NativeEquipmentTechniquePrecisionRollPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeCombatTimedRollPlan? Roll = null,
    NativeEquipmentTechniqueChild? Child = null, NativeEquipmentPrecisionGrant? Grant = null,
    string? Reason = null);
internal interface INativeEquipmentTechniquePrecisionRollAuthority : INativeEquipmentPrecisionAuthority,
    INativeCombatTimedRollAuthority, INativeGrappleEquipmentAuthority, INativeCombatTargetMappingAuthority
{
    // Verify actual paid parent, ordered dispositions, complete precision
    // declaration history, current geometry, occupation and source eligibility.
    // The owner must retain the exact child, grant and actual timed roll.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeGrappleState grapples,
        long mappingRevision, long effectRevision, NativeEquipmentTechniquePrecisionRollRequest request);
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeGrappleState grapples,
        long mappingRevision, long effectRevision, NativeEquipmentTechniquePrecisionRollRequest request,
        NativeEquipmentTechniquePrecisionRollPlan candidate);
}

public sealed partial class NativeEquipmentQualifications
{
    // Historical roll evidence is read-only; the terminal owner independently
    // loads/verifies its provenance and exact grant. A later opposed check may
    // advance the current child beyond the contact's provisional checkpoint.
    private bool MatchesTechniquePrecisionRoll(NativeCombatActivityState actor, NativeCombatEventState events,
        NativeEquipmentTechniqueChild child, NativeEquipmentPrecisionEvidence? precision,
        NativeEquipmentTechniquePrecisionRollPlan? history, NativeVerifiedCombatAttackRequest? attack = null)
    {
        if (!child.Step.LongTetherSelected) return history is null && precision is null;
        return precision is { Grants: { Count: 1 } grants } &&
            history is { Status: "ready-for-owner-commit", Envelope: { } envelope,
                Child: { } rolledChild, Grant: { } grant,
                Roll: { Status: "ready-for-owner-commit", CommittedAttack: { } actual,
                    Events: { } prior, Envelope: { } rollEnvelope } } &&
            child == rolledChild && grant == grants[0] &&
            envelope.RulesetId == catalog.RulesetId && envelope.Fingerprint == catalog.Fingerprint &&
            envelope.EncounterId == actor.EncounterId && envelope.ActorId == actor.ActorId &&
            envelope.SourceId == child.TraitId && envelope.ActivityId == child.ChildEventId &&
            envelope.TargetId == child.Step.TargetId && envelope.OperationId == rollEnvelope.OperationId &&
            envelope.CheckpointId == rollEnvelope.CheckpointId &&
            envelope.NewReceiptIds is { Count: 2 } &&
            envelope.NewReceiptIds.ToHashSet(StringComparer.Ordinal).SetEquals(new[] { envelope.OperationId, envelope.CheckpointId }) &&
            envelope.OperationId != envelope.CheckpointId &&
            prior.EncounterId == events.EncounterId && prior.Revision <= events.Revision &&
            prior.Stack?.LastOrDefault() is { Phase: NativeCombatEventPhase.During } old &&
            events.Stack?.LastOrDefault() is { Phase: NativeCombatEventPhase.During } current &&
            old.Opening == current.Opening && old.ProvisionalEvidenceId == envelope.OperationId &&
            actual.EventId == child.ChildEventId && actual.AttackerId == actor.ActorId &&
            actual.DefenderId == child.Step.TargetId && actual.SourceId == child.TraitId &&
            (attack is null || actual == attack && current.ProvisionalEvidenceId == envelope.OperationId);
    }

    internal NativeEquipmentTechniquePrecisionRollPlan PlanTechniquePrecisionRoll(NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeGrappleState grapples,
        long mappingRevision, long effectRevision, NativeEquipmentTechniquePrecisionRollRequest request,
        INativeEquipmentTechniquePrecisionRollAuthority authority)
    {
        static NativeEquipmentTechniquePrecisionRollPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (r.Child is not { Step: { LongTetherSelected: true } step } child ||
            r.Target is not { Target: { Kind: NativeCombatTargetKind.Creature } binding,
                Actor: { } a, TargetCombatant: { } t } ||
            r.Source is not { Item: { } item, Source: { } selected,
                Precision: { Grants: { Count: 1 } grants } precision, Occupation: { } occupation } ||
            r.Roll is not { Attack: { } attack, Save: null, Checkpoint: { } cp, Effects: { } effects } roll ||
            grants[0]?.Use?.TraitId != LongTetherTrait ||
            actor.ActorId == target.ActorId || binding.TargetId != target.ActorId || step.TargetId != target.ActorId ||
            attack.EventId != child.ChildEventId || attack.SourceId != child.TraitId ||
            attack.AttackerId != actor.ActorId || attack.DefenderId != target.ActorId ||
            attack.AttackerSizeId != a.SizeId || attack.DefenderSizeId != t.SizeId ||
            attack.AttackKind != "melee" || attack.Training?.Kind != NativeCombatAttackSourceKind.Weapon ||
            attack.OffensiveGrant is not null || effects.HoldingId != item.HoldingId ||
            occupation.EncounterId != actor.EncounterId || occupation.ActorId != actor.ActorId ||
            occupation.EventId != child.ChildEventId ||
            occupation.HoldingIds?.Contains(item.HoldingId, StringComparer.Ordinal) != true ||
            occupation.LimbIds is null || occupation.LimbIds.Count < selected.HandsUsed)
            return Fail("invalid-input", "Exact paid selected constituent, source, mapped target and occupation required.");
        if (r.ExpectedTargetRevision != target.Revision || roll.ExpectedActivityRevision != actor.Revision ||
            cp.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Current participants or event changed.");
        var mapped = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events, mappingRevision, authority);
        if (mapped is not null) return Fail(mapped, "Exact mapped constituent target required.");
        var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, occupation, authority);
        if (available.Status != "resolved") return Fail(available.Status, available.Reason ?? "Constituent source unavailable.");
        var eligibility = ValidateTechniqueChild(actor, events, r.Source.Projection, item, r.Commitment, child,
            r.SettledChildEventIds, precision.CommittedUses, actor.Revision, selected, cp,
            precision: precision, precisionAuthority: authority, preRoll: true, prefix: r.Prefix);
        if (eligibility.Status != "resolved" || eligibility.Profile is not { Delivery: "melee" } profile)
            return Fail(eligibility.Status == "resolved" ? "invalid-input" : eligibility.Status,
                eligibility.Reason ?? "Selected constituent reach rejected.");
        var qualification = AttackQualification(profile);
        if (qualification == NativeCombatWeaponQualification.Unknown || attack.Training.WeaponQualification != qualification)
            return Fail("qualification-required", "Use the verified selected weapon's training.");
        bool contact = step.Kind is NativeEquipmentTechniqueStepKind.DisplacementContest or
            NativeEquipmentTechniqueStepKind.TripContest or NativeEquipmentTechniqueStepKind.WeaponGrappleContest;
        if (contact ? attack.DefenseProfile != NativeDefenseProfile.Touch :
            (profile.Defense == "normal" ? attack.DefenseProfile != NativeDefenseProfile.Normal :
                profile.Defense != "touch" || attack.DefenseProfile != NativeDefenseProfile.Touch))
            return Fail("invalid-input", "Use the applicable constituent defense, not another attack.");
        var grant = grants[0];
        var frame = events.Stack[^1];
        var prior = new HashSet<string>(StringComparer.Ordinal) {
            child.ChildEventId, child.DeclarationEventId, child.ParentOperationId.ToString("D"),
            grant.Use.EventId, grant.Use.OperationId.ToString("D"), item.HoldingId, frame.Opening.EvidenceId };
        if (frame.ReevaluationEvidenceId is { } reevaluation) prior.Add(reevaluation);
        foreach (var sibling in r.Commitment.Children!) prior.Add(sibling.ChildEventId);
        if (prior.Contains(roll.RollReceiptId) || prior.Contains(cp.CommandId))
            return Fail("duplicate-event", "Roll receipts cannot alias the paid declaration or source.");
        if (!authority.Authorizes(catalog, actor, target, events, grapples, mappingRevision, effectRevision, r))
            return Fail("unauthorized", "Actual selected child and complete pre-roll eligibility not verified.");
        var timed = NativeCombatTimedRoll.Plan(catalog, actor, events, effectRevision, roll, authority);
        if (timed.Status != "ready-for-owner-commit" || timed.Envelope is not { } envelope)
            return Fail(timed.Status, timed.Reason ?? "Actual constituent roll rejected.");
        envelope = envelope with { Revisions = Array.AsReadOnly(envelope.Revisions.Concat(new NativeCombatExecutionRevision[] {
            new("activity", target.ActorId, target.Revision, target.Revision),
            new("equipment-holding", item.HoldingId, item.Revision, item.Revision),
            new("grapples", grapples.EncounterId, grapples.Revision, grapples.Revision),
            new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision)
        }).ToArray()) };
        var candidate = new NativeEquipmentTechniquePrecisionRollPlan("ready-for-owner-commit", envelope, timed, child, grant);
        return authority.CanReceiveAtomically(catalog, actor, target, events, grapples, mappingRevision, effectRevision, r, candidate)
            ? candidate : Fail("owner-transaction-unavailable", "Selected constituent roll requires atomic receiving.");
    }
}
