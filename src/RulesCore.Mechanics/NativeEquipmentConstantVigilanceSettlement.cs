using RulesCore.Content;

namespace RulesCore.Mechanics;

// Constant Vigilance explicitly authorizes one melee attack. Ordinary
// opportunity attacks and other authored movement triggers are unchanged.
internal sealed record NativeConstantVigilanceRequest(NativeEquipmentOperationalContext Context,
    NativeStandardEquipmentAttackRequest Source, NativeGrappleEquipmentUse Occupation,
    NativeMovementInterruptionRequest Interruption);
internal sealed record NativeConstantVigilanceReceipt(NativeMovementAttackGrant Attack,
    NativeEquipmentMasteryUse Use, string AttackEventId, NativeStandardEquipmentAttackRequest Source,
    string ProfileId, string Defense, string DamageType);
internal sealed record NativeConstantVigilancePlan(string Status,
    NativeCombatActivityState? Reactor = null, NativeCombatEventState? Events = null,
    NativeConstantVigilanceReceipt? Receipt = null, string? Reason = null);
internal sealed record NativeConstantVigilanceAttackRequest(NativeConstantVigilanceReceipt Receipt,
    NativeStandardEquipmentAttackRequest Source, NativeGrappleEquipmentUse Occupation,
    NativeMovementAttackSettlementRequest Settlement);
internal interface INativeConstantVigilanceAuthority : INativeMovementInterruptionAuthority,
    INativeMovementAttackSettlementAuthority, INativeGrappleEquipmentAuthority
{
    // Verify actual entry checkpoint and melee reach, exact equipped
    // weapon and grip, perception/response restrictions, logical refresh,
    // complete history, paid Reaction and unique constituent identity.
    // Atomically commit payment, interruption, use and one attack grant.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState mover,
        NativeCombatActivityState reactor, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeGrappleState grapples, NativeConstantVigilanceRequest request);
    // Verify actual paid/unconsumed receipt (not a staged plan), current
    // weapon/reach/occupation and all ordinary attack/damage consequences.
    // Commit consumed grant and consequences without another payment.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState mover,
        NativeCombatActivityState reactor, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeGrappleState grapples, NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeConstantVigilanceAttackRequest request);
}

public sealed partial class NativeEquipmentQualifications
{
    private static bool EntryOccupation(NativeGrappleEquipmentUse? occupation,
        NativeCombatActivityState reactor, NativeVerifiedEquipmentItem item,
        NativeStandardEquipmentAttackRequest source, string eventId) =>
        occupation is not null && occupation.EncounterId == reactor.EncounterId &&
        occupation.ActorId == reactor.ActorId && occupation.EventId == eventId &&
        occupation.HoldingIds is not null && occupation.HoldingIds.Contains(item.HoldingId, StringComparer.Ordinal) &&
        occupation.LimbIds is not null && occupation.LimbIds.Count >= source.HandsUsed;

    internal NativeConstantVigilancePlan BeginConstantVigilance(NativeCombatActivityState mover,
        NativeCombatActivityState reactor, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeGrappleState grapples, NativeConstantVigilanceRequest request,
        INativeConstantVigilanceAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(mover);
        ArgumentNullException.ThrowIfNull(reactor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeConstantVigilancePlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.constant-vigilance";
        var r = request;
        if (!NativeCombatActivityResolution.Valid(reactor) || !NativeCombatActivityResolution.Valid(mover) ||
            reactor.EncounterId != grapples.EncounterId || reactor.EncounterId != events.EncounterId ||
            mover.EncounterId != reactor.EncounterId ||
            r.Context is not { Window: NativeEquipmentOperationalWindow.MovementEntry,
                ActualMovementEntryVerified: true } context ||
            context.ActorId != reactor.ActorId || context.TargetId != mover.ActorId ||
            !ValidId(context.AttackEventId) || r.Source is not { DistanceFeet: >= 0 } source ||
            CategoryOf(source.EquipmentTypeId) != "weapon" ||
            r.Interruption is not { Response: { Kind: NativeCombatMovementResponseKind.AuthoredMovementReaction,
                AuthoredGrantId: trait, AuthoredTriggerSatisfied: true,
                AuthoredTiming: NativeCombatEventPhase.Before, SpecificDisengageException: false,
                AdditionalReactionGrantId: null } response, Reaction: { } payment, Opening: { } opening } ||
            context.EventId != payment.EventId || payment.SourceId != trait ||
            context.AttackEventId == payment.EventId || context.AttackEventId == response.MovementEventId ||
            context.AttackEventId == opening.CommandId ||
            !EntryOccupation(r.Occupation, reactor, item, source, payment.EventId))
            return Fail("invalid-input", "Exact eligible entry Reaction, weapon and one constituent attack required.");
        if (response.WithinReachBefore || !response.WithinReachAfter ||
            response.Cause is not (NativeCombatMovementCause.OwnMovementOrAction or
                NativeCombatMovementCause.CompelledUsingOwnMovementOrAction))
            return Fail("not-triggered", "Actual entry using the mover's movement or action required.");
        if (reactor.Revision != payment.ExpectedRevision || mover.Revision != r.Interruption.ExpectedMoverRevision ||
            events.Revision != opening.ExpectedRevision)
            return Fail("stale-revision", "Current actor or event state changed.");
        if (!authority.Authorizes(catalog, mover, reactor, events, projection, item, grapples, r))
            return Fail("unauthorized", "Actual movement entry, source and history not verified.");
        var staged = StageOperationalMastery(projection, item, source, trait, context);
        if (staged.Status != "staged" || staged.Use is not { } use)
            return Fail(staged.Status, "Constant Vigilance entitlement unavailable.");
        if (staged.Effect != NativeEquipmentOperationalEffect.MovementEntryReactionAttack ||
            staged.RequiredActivity != "reaction" || staged.TargetId != mover.ActorId ||
            staged.HoldingId != item.HoldingId || staged.HoldingRevision != item.Revision ||
            staged.AttackEventId != context.AttackEventId)
            return Fail("invalid-input", "Exact authored melee entry response required.");
        var selected = ResolveVerifiedItemAttackProfile(projection, item, source);
        if (selected.Status != "resolved" || selected.Profile is not { } profile)
            return Fail(selected.Status, "Current melee profile unavailable.");
        if (!SupportedOrdinaryMeleeSource(source, profile) || profile.ProfileId != staged.ProfileId)
            return Fail("adjudication-required", "Only the eligible ordinary melee attack is received here.");
        var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, r.Occupation, authority);
        if (available.Status != "resolved")
            return Fail(available.Status, available.Reason ?? "Required equipment or limbs unavailable.");
        var begun = NativeMovementInterruptionResolution.Begin(mover, reactor, events, r.Interruption, authority);
        if (begun.Status != "resolved" || begun.Reactor is null || begun.Events is null)
            return Fail(begun.Status, begun.Reason ?? "Entry Reaction commitment rejected.");
        if (begun.OrdinaryAttack is not null)
            return Fail("invalid-input", "Do not infer an ordinary opportunity attack from the authored entry trigger.");
        var grant = new NativeMovementAttackGrant(reactor.EncounterId, response.MovementEventId,
            response.CheckpointId, payment.EventId, reactor.ActorId, mover.ActorId, trait);
        return new("resolved", begun.Reactor, begun.Events,
            new(grant, use, context.AttackEventId!, source, profile.ProfileId!, profile.Defense!, profile.DamageType!));
    }

    internal NativeMovementAttackSettlementPlan PlanConstantVigilanceAttack(NativeCombatActivityState mover,
        NativeCombatActivityState reactor, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeGrappleState grapples, NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeConstantVigilanceAttackRequest request, INativeConstantVigilanceAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeMovementAttackSettlementPlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.constant-vigilance";
        var r = request;
        if (r.Receipt is not { Attack: { } grant, Use: { } use, Source: { } declared } receipt ||
            grant.SourceId != trait || use.TraitId != trait || use.ActorId != reactor.ActorId ||
            use.EventId != grant.ReactionEventId || use.OriginatingAttackId != receipt.AttackEventId ||
            grant.EncounterId != reactor.EncounterId || grant.ReactorId != reactor.ActorId ||
            grant.TargetId != mover.ActorId || use.HoldingId != item.HoldingId ||
            use.HoldingRevision != item.Revision || r.Source is not { DistanceFeet: >= 0 } source ||
            (source with { DistanceFeet = declared.DistanceFeet }) != declared ||
            r.Settlement is not { Attack: { } attack } settlement || settlement.Grant != grant ||
            attack.EventId != receipt.AttackEventId || attack.Training is not { Kind: NativeCombatAttackSourceKind.Weapon } ||
            attack.AttackerPosture != reactor.DefensePosture ||
            attack.DefenseProfile != (receipt.Defense == "normal" ? NativeDefenseProfile.Normal : NativeDefenseProfile.Touch) ||
            !EntryOccupation(r.Occupation, reactor, item, source, attack.EventId) ||
            grapples.EncounterId != reactor.EncounterId)
            return Fail("invalid-input", "Exact paid entry attack and current source required.");
        if (settlement.ExpectedReactorRevision != reactor.Revision ||
            settlement.ExpectedMoverRevision != mover.Revision || settlement.Resolution.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Current actor or event changed.");
        if (!authority.Authorizes(catalog, mover, reactor, events, projection, item, grapples, health, magic, r))
            return Fail("unauthorized", "Actual unconsumed entry receipt and complete consequences not verified.");
        var selected = ResolveVerifiedItemAttackProfile(projection, item, source);
        if (selected.Status != "resolved" || selected.Profile is not { } profile)
            return Fail(selected.Status, "Current melee source unavailable.");
        if (!SupportedOrdinaryMeleeSource(source, profile) || profile.ProfileId != receipt.ProfileId ||
            profile.Defense != receipt.Defense || profile.DamageType != receipt.DamageType ||
            profile.Training?.Coverage.Proficient != true ||
            attack.Training.WeaponQualification != NativeCombatWeaponQualification.Proficient)
            return Fail("qualification-required", "Exact eligible trained melee profile required.");
        var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, r.Occupation, authority);
        if (available.Status != "resolved")
            return Fail(available.Status, available.Reason ?? "Required equipment or limbs unavailable.");
        return NativeMovementAttackSettlement.Plan(catalog, reactor, mover, events, health, magic, settlement, authority);
    }
}
