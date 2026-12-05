using RulesCore.Content;

namespace RulesCore.Mechanics;

// Ordinary manufactured melee attacks pay an Attack Action slot before
// outcome settlement. The existing owner retains the receipt; these are
// candidates, not persisted transactions or independently granted attacks.
internal sealed record NativeMeleeCommitmentRequest(string TargetId,
    NativeStandardEquipmentAttackRequest Source, NativeCombatActivityCommand Commitment,
    NativeCombatEventCommand Checkpoint, NativeGrappleEquipmentUse Occupation,
    NativeEquipmentPrecisionEvidence? Precision = null);
internal sealed record NativeMeleeCommitmentReceipt(string EncounterId, string ActorId,
    string AttackEventId, string SourceId, string TargetId, string CommandId, string EvidenceId,
    string HoldingId, long HoldingRevision, NativeStandardEquipmentAttackRequest Source,
    string ProfileId, string Defense, string DamageType, NativeEquipmentPrecisionEvidence? Precision = null);
internal sealed record NativeMeleeCommitmentPlan(string Status,
    NativeCombatActivityState? Activity = null, NativeCombatEventState? Events = null,
    NativeMeleeCommitmentReceipt? Receipt = null, string? Reason = null);
internal sealed record NativeMeleeOutcomeRequest(NativeMeleeCommitmentReceipt Receipt,
    long ExpectedActivityRevision, NativeStandardEquipmentAttackRequest Source,
    NativeGrappleEquipmentUse Occupation, NativeVerifiedCombatAttackRequest Attack,
    NativeCombatEventCommand Resolution, NativeCombatHealthSettlementRequest? Damage = null,
    string? HistoricalPrecisionRollReceiptId = null);
internal sealed record NativeMeleeOutcomePlan(string Status, NativeCombatEventState? Events = null,
    NativeVerifiedCombatAttackResult? Attack = null, NativeCombatHealthSettlementPlan? Damage = null,
    string? ConsumedCommitmentId = null, string? Reason = null);

internal interface INativeEquipmentMeleeAuthority : INativeGrappleEquipmentAuthority,
    INativeCombatHealthSettlementAuthority, INativeCombatEventAuthority
{
    // Verify actual current item, source entitlement, grip, geometry,
    // complete occupation and payment facts, timing and non-replay.
    // Commit activity, event and receipt together; no dice at this stage.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, NativeMeleeCommitmentRequest request);

    // Verify an actual committed, unconsumed receipt (not a staged plan),
    // current source, target, geometry, rolls, all modifiers and complete
    // consequences, including any defensive responses and dependent effects.
    // Commit the exact terminal event, consequences and consumed receipt
    // together. Cancellation uses the existing event owner; no refund inferred.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, NativeHealthState health,
        NativeMagicLifecycleSnapshot magic, NativeMeleeOutcomeRequest request);
}

internal interface INativePrecisionMeleeOutcomeAuthority : INativeEquipmentPrecisionAuthority
{
    // Load the actual owner-committed precision timed roll; do not replay
    // the roll or any consumed effect when verifying its terminal delivery.
    NativePrecisionMeleeRollPlan? LoadPrecisionRoll(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeMeleeOutcomeRequest request);
}

public sealed partial class NativeEquipmentQualifications
{
    private static bool OrdinaryMeleeProfile(NativeStandardEquipmentAttackResult profile) =>
        profile.Delivery == "melee" && profile.DistanceBand == "melee" &&
        profile.EffectTraitId is null && profile.Ammunition is null &&
        ValidId(profile.ProfileId) && ValidId(profile.DamageType) &&
        profile.Defense is "normal" or "touch";

    // Shield bash uses the selected shield type's numerical training,
    // rather than a separate weapon proficiency or an extra attack grant.
    private bool SupportedOrdinaryMeleeSource(NativeStandardEquipmentAttackRequest source,
        NativeStandardEquipmentAttackResult profile) =>
        OrdinaryMeleeProfile(profile) &&
        (CategoryOf(source.EquipmentTypeId) == "weapon" ||
            (CategoryOf(source.EquipmentTypeId) == "shield" && profile.ProfileId == "bash" &&
                profile.GoverningAbility == "strength" && profile.DamageType == "bludgeoning" &&
                profile.Defense == "normal" && profile.Training?.Coverage.TrainingLevel is >= 0));

    private static bool MeleeOccupationMatches(NativeGrappleEquipmentUse? occupation,
        NativeCombatActivityState actor, string eventId, NativeVerifiedEquipmentItem item,
        NativeStandardEquipmentAttackRequest source) =>
        occupation is not null && occupation.EncounterId == actor.EncounterId &&
        occupation.EventId == eventId && occupation.ActorId == actor.ActorId &&
        occupation.HoldingIds is not null && occupation.HoldingIds.Contains(item.HoldingId, StringComparer.Ordinal) &&
        occupation.LimbIds is not null && occupation.LimbIds.Count >= source.HandsUsed;

    internal NativeMeleeCommitmentPlan PlanMeleeCommitment(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, NativeMeleeCommitmentRequest request,
        INativeEquipmentMeleeAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeMeleeCommitmentPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            actor.EncounterId != grapples.EncounterId || !ValidId(r.TargetId) || r.TargetId == actor.ActorId ||
            r.Source is not { DistanceFeet: >= 0 } source ||
            !ValidId(source.EquipmentTypeId) || CategoryOf(source.EquipmentTypeId) is not ("weapon" or "shield") ||
            r.Commitment is not { Kind: NativeCombatActivityKind.IndividualAttack, Payment: NativeCombatPayment.AttackSlot } pay ||
            !ValidId(pay.AttackSequenceId) || pay.EncounterId != actor.EncounterId ||
            pay.ActorId != actor.ActorId || pay.TurnId != actor.TurnId || !ValidId(pay.EventId) ||
            !ValidId(pay.SourceId) || pay.OffensiveProcedureId is not null || pay.OffensiveTargetId is not null ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Provisional } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || checkpoint.ActivityId != pay.EventId ||
            !ValidId(checkpoint.CommandId) || !ValidId(checkpoint.EvidenceId) ||
            new[] { pay.EventId, checkpoint.CommandId, checkpoint.EvidenceId }.Distinct(StringComparer.Ordinal).Count() != 3 ||
            !MeleeOccupationMatches(r.Occupation, actor, pay.EventId, item, source))
            return Fail("invalid-input", "Exact ordinary melee attack slot, source and occupation required.");
        if (actor.Revision != pay.ExpectedRevision || events.Revision != checkpoint.ExpectedRevision)
            return Fail("stale-revision", "Activity or event state changed.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.Before } frame ||
            frame.Opening.ActivityId != pay.EventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != pay.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity)
            return Fail("invalid-timing", "Commit only the exact unresolved Before window.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted attack first.");
        NativeStandardEquipmentAttackResult profile;
        if (r.Precision is { } precision)
        {
            if (authority is not INativeEquipmentPrecisionAuthority precisionAuthority ||
                precision.Grants is not { Count: >= 1 and <= 2 })
                return Fail("unauthorized", "Exact committed precision grant authority required.");
            var eligible = ApplyPrecisionCore(actor, events, projection, item,
                new(pay.EventId, r.TargetId, false, source, actor.Revision, events.Revision,
                    precision.CommittedUses, precision.Grants), precisionAuthority, eligibilityOnly: true);
            if (eligible.Status != "resolved" || eligible.BaseProfile is not { Delivery: "melee" } baseProfile)
                return Fail(eligible.Status == "resolved" ? "invalid-input" : eligible.Status, "Precision melee eligibility rejected.");
            profile = baseProfile with { DistanceBand = "melee" };
        }
        else
        {
            var selected = ResolveVerifiedItemAttackProfile(projection, item, source);
            if (selected.Status != "resolved" || selected.Profile is not { } ordinary)
                return Fail(selected.Status, "Current melee profile unavailable.");
            profile = ordinary;
        }
        if (!SupportedOrdinaryMeleeSource(source, profile))
            return Fail("adjudication-required", "Use the applicable specialized delivery receiver.");
        var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, r.Occupation, authority);
        if (available.Status != "resolved")
            return Fail(available.Status, available.Reason ?? "Required equipment or limbs unavailable.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, grapples, r))
            return Fail("unauthorized", "Actual source and commitment not verified.");
        var committed = NativeCombatCommitmentResolution.Plan(actor, events, pay, checkpoint, authority, authority);
        if (committed.Status != "resolved" || committed.Activity is null || committed.Events is null)
            return Fail(committed.Status, committed.Reason ?? "Ordinary attack commitment rejected.");
        return new("resolved", committed.Activity, committed.Events,
            new(actor.EncounterId, actor.ActorId, pay.EventId, pay.SourceId, r.TargetId,
                checkpoint.CommandId, checkpoint.EvidenceId!, item.HoldingId, item.Revision,
                source, profile.ProfileId!, profile.Defense!, profile.DamageType!, r.Precision));
    }

    internal NativeMeleeOutcomePlan VerifyMeleeOutcome(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, NativeHealthState health,
        NativeMagicLifecycleSnapshot magic, NativeMeleeOutcomeRequest request,
        INativeEquipmentMeleeAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(magic);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeMeleeOutcomePlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || !NativeHealthResolution.Valid(health) ||
            !NativeMagicalPersistence.Valid(magic) || actor.EncounterId != events.EncounterId ||
            actor.EncounterId != grapples.EncounterId || r.Receipt is not { } receipt ||
            receipt.EncounterId != actor.EncounterId || receipt.ActorId != actor.ActorId ||
            !ValidId(receipt.AttackEventId) || !ValidId(receipt.SourceId) || !ValidId(receipt.TargetId) ||
            receipt.TargetId == actor.ActorId || !ValidId(receipt.CommandId) || !ValidId(receipt.EvidenceId) ||
            !ValidId(receipt.ProfileId) || !ValidId(receipt.DamageType) ||
            receipt.Defense is not ("normal" or "touch") ||
            receipt.HoldingId != item.HoldingId || receipt.HoldingRevision != item.Revision ||
            receipt.Source is not { } declared || r.Source is not { DistanceFeet: >= 0 } source ||
            (source with { DistanceFeet = declared.DistanceFeet }) != declared ||
            !ValidId(source.EquipmentTypeId) || CategoryOf(source.EquipmentTypeId) is not ("weapon" or "shield") ||
            !MeleeOccupationMatches(r.Occupation, actor, receipt.AttackEventId, item, source) ||
            r.Attack is not { } attack || attack.EncounterId != actor.EncounterId ||
            attack.EventId != receipt.AttackEventId || attack.AttackerId != actor.ActorId ||
            attack.DefenderId != receipt.TargetId || attack.SourceId != receipt.SourceId ||
            attack.AttackKind != "melee" || attack.Training is not { Kind: NativeCombatAttackSourceKind.Weapon } ||
            attack.OffensiveGrant is not null || attack.AttackerPosture != actor.DefensePosture ||
            attack.DefenseProfile != (receipt.Defense == "normal" ? NativeDefenseProfile.Normal : NativeDefenseProfile.Touch) ||
            r.Resolution is not { Operation: NativeCombatEventOperation.Resolve, Outcome: NativeCombatEventOutcome.Completed } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || checkpoint.ActivityId != receipt.AttackEventId ||
            !ValidId(checkpoint.CommandId))
            return Fail("invalid-input", "Exact committed melee source and matching current attack required.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != checkpoint.ExpectedRevision)
            return Fail("stale-revision", "Activity or event state changed.");
        if (magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current magical catalog required.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During } frame ||
            frame.Opening.ActivityId != receipt.AttackEventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != receipt.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity)
            return Fail("invalid-timing", "Settle only the exact committed unresolved attack.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted attack first.");
        NativeStandardEquipmentAttackResult profile;
        if (receipt.Precision is { } precision)
        {
            if (authority is not INativePrecisionMeleeOutcomeAuthority precisionAuthority ||
                precision.Grants is not { Count: >= 1 and <= 2 })
                return Fail("unauthorized", "Exact committed precision grant and roll authority required.");
            if (!ValidId(r.HistoricalPrecisionRollReceiptId) ||
                frame.ProvisionalEvidenceId != r.HistoricalPrecisionRollReceiptId)
                return Fail("invalid-timing", "Exact historical precision roll checkpoint required.");
            var history = precisionAuthority.LoadPrecisionRoll(catalog, actor, events, projection, item, r);
            if (history is null) return Fail("unauthorized", "Actual committed precision roll unavailable.");
            if (history is not { Status: "ready-for-owner-commit", Envelope: { } envelope,
                    Receipt: { } previous, Roll: { Status: "ready-for-owner-commit",
                        Events: { } old, CommittedAttack: { } committed, Attack: { } historicalAttack } } ||
                previous != receipt || committed != attack || historicalAttack.Status is not ("resolved" or "critical-resolution-required") ||
                old.EncounterId != events.EncounterId || old.Revision > events.Revision ||
                old.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During } oldFrame ||
                oldFrame.Opening != frame.Opening || oldFrame.ProvisionalEvidenceId != r.HistoricalPrecisionRollReceiptId ||
                envelope.RulesetId != catalog.RulesetId || envelope.Fingerprint != catalog.Fingerprint ||
                envelope.EncounterId != events.EncounterId || envelope.ActorId != actor.ActorId ||
                envelope.TargetId != receipt.TargetId || envelope.SourceId != receipt.SourceId ||
                envelope.ActivityId != receipt.AttackEventId || envelope.OperationId != r.HistoricalPrecisionRollReceiptId ||
                envelope.NewReceiptIds is not { Count: 2 } ||
                !envelope.NewReceiptIds.ToHashSet(StringComparer.Ordinal).SetEquals(new[] { envelope.OperationId, envelope.CheckpointId }) ||
                envelope.NewReceiptIds.Any(id => !ValidId(id) || id == receipt.CommandId || id == receipt.EvidenceId ||
                    id == receipt.AttackEventId || id == checkpoint.CommandId || id == checkpoint.EvidenceId ||
                    id == r.Damage?.Damage.EventId) || envelope.OperationId == envelope.CheckpointId)
                return Fail("invalid-input", "Exact historical precision source, adjusted roll and distinct receipts required.");
            var eligible = ApplyPrecisionCore(actor, events, projection, item,
                new(receipt.AttackEventId, receipt.TargetId, false, source, actor.Revision, events.Revision,
                    precision.CommittedUses, precision.Grants, attack), precisionAuthority,
                committedWindow: true, resolveRoll: false);
            if (eligible.Status != "resolved" || eligible.BaseProfile is not { Delivery: "melee" } baseProfile ||
                eligible.AttackRequest != attack)
                return Fail(eligible.Status == "resolved" ? "invalid-input" : eligible.Status,
                    "Current attack must retain the exact committed precision adjustment.");
            profile = baseProfile with { DistanceBand = "melee" };
        }
        else
        {
            if (r.HistoricalPrecisionRollReceiptId is not null)
                return Fail("invalid-input", "Unrelated precision roll receipt.");
            var selected = ResolveVerifiedItemAttackProfile(projection, item, source);
            if (selected.Status != "resolved" || selected.Profile is not { } ordinary)
                return Fail(selected.Status, "Current melee profile unavailable.");
            profile = ordinary;
        }
        if (!SupportedOrdinaryMeleeSource(source, profile) || profile.ProfileId != receipt.ProfileId ||
            profile.Defense != receipt.Defense || profile.DamageType != receipt.DamageType)
            return Fail("invalid-input", "Current profile no longer matches the committed attack.");
        if (CategoryOf(source.EquipmentTypeId) == "shield")
        {
            var qualification = profile.Training!.Coverage.TrainingLevel >= 1
                ? NativeCombatWeaponQualification.Proficient : NativeCombatWeaponQualification.Nonproficient;
            if (attack.Training.WeaponQualification != qualification)
                return Fail("qualification-required", "Shield bash must use the verified shield type's training.");
        }
        var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, r.Occupation, authority);
        if (available.Status != "resolved")
            return Fail(available.Status, available.Reason ?? "Required equipment or limbs unavailable.");
        var receipts = new HashSet<string>(StringComparer.Ordinal);
        if (new[] { receipt.AttackEventId, receipt.CommandId, receipt.EvidenceId, checkpoint.CommandId }
            .Any(x => !receipts.Add(x)))
            return Fail("invalid-input", "Distinct commitment and outcome receipts required.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, grapples, health, magic, r))
            return Fail("unauthorized", "Actual committed attack and complete consequences not verified.");
        var rolled = NativeVerifiedCombatAttack.Resolve(catalog, attack, authority);
        if (rolled.Status is not ("resolved" or "critical-resolution-required") || rolled.Attack?.Hit is not bool hit)
            return Fail(rolled.Status, rolled.Reason ?? "Attack unresolved.");
        if (hit)
        {
            if (r.Damage is not { Damage: { } d })
                return Fail("damage-required", "Receive exact verified hit damage.");
            if (d.Origin != NativeDamageOriginKind.Attack || d.Attack != attack ||
                !ValidId(d.EventId) || !receipts.Add(d.EventId))
                return Fail("invalid-input", "Damage must match the exact attack and use a distinct receipt.");
        }
        else
        {
            if (rolled.Status != "resolved")
                return Fail("critical-resolution-required", "Critical failure requires separate settlement.");
            if (r.Damage is not null)
                return Fail("invalid-input", "Ordinary miss does not authorize hit damage.");
        }
        return new("verified", Attack: rolled, ConsumedCommitmentId: receipt.CommandId);
    }

    internal NativeMeleeOutcomePlan PlanMeleeOutcome(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, NativeHealthState health,
        NativeMagicLifecycleSnapshot magic, NativeMeleeOutcomeRequest request,
        INativeEquipmentMeleeAuthority authority)
    {
        var verified = VerifyMeleeOutcome(actor, events, projection, item, grapples, health, magic, request, authority);
        if (verified.Status != "verified") return verified;
        NativeCombatHealthSettlementPlan? damage = null;
        if (request.Damage is { } dr)
        {
            damage = NativeCombatHealthSettlement.PlanDamage(catalog, health, magic, dr, authority);
            if (damage.Status != "resolved" || damage.Health is null || damage.Magic is null)
                return new(damage.Status, Reason: damage.Reason ?? "Hit consequences unresolved.");
        }
        var advanced = NativeCombatEventResolution.Plan(events, request.Resolution, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return new(advanced.Status, Reason: advanced.Reason ?? "Melee completion rejected.");
        return new("resolved", advanced.State, verified.Attack, damage, verified.ConsumedCommitmentId);
    }
}
