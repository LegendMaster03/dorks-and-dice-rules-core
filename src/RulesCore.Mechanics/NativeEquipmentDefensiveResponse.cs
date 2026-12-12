using RulesCore.Content;

namespace RulesCore.Mechanics;

// Improvements are derived from the resolved holding, not selected as a
// second reaction. Only these three authored activation procedures enter
// the generic defensive response; passive effects are separate.
internal enum NativeEquipmentResponseKind { Parry, Block, Interception }
internal sealed record NativeEquipmentResponseSource(NativeEquipmentResponseKind Kind,
    NativeStandardEquipmentAttackRequest Source, NativeEquipmentDefenseContext Context,
    NativeGrappleEquipmentUse Occupation, bool EquippedAndPhysicalStateVerified,
    bool BaseShieldStatisticsVerified = false, NativeVerifiedShieldStatistics? ActualShieldStatistics = null);
internal sealed record NativeEquipmentResponseBeginRequest(NativeEquipmentResponseSource Equipment,
    NativeDefensiveResponseRequest Response);
internal sealed record NativePendingEquipmentResponse(NativePendingDefensiveResponse Pending,
    NativeEquipmentResponseKind Kind, NativeStandardEquipmentAttackRequest Source,
    NativeEquipmentDefenseContext Context, NativeEquipmentDefenseCandidate Candidate);
internal sealed record NativeEquipmentResponseSettleRequest(NativePendingEquipmentResponse Pending,
    NativeEquipmentResponseSource Equipment, long ExpectedActivityRevision,
    string CommandId, long ExpectedEventRevision, string EvidenceId, int? DieFace = null);
internal sealed record NativeEquipmentResponsePlan(string Status, NativeCombatActivityState? Activity = null,
    NativeCombatEventState? Events = null, NativePendingEquipmentResponse? Pending = null,
    NativeDefensiveEffectGrant? Grant = null, NativeEquipmentMasteryUse? Use = null,
    int? DieFace = null, string? Reason = null);

internal interface INativeEquipmentResponseAuthority : INativeDefensiveResponseAuthority, INativeGrappleEquipmentAuthority
{
    // Verify actual incoming attack, pre-outcome or grouped hit window,
    // holding/equipped grip, applicable defense and shield AC, current
    // training, complete history, reaction restrictions and ally geometry.
    // Atomically commit reaction, event and pending source-specific candidate.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeEquipmentResponseBeginRequest request);
    // Verify exact retained pending receipt and paid reaction, actual current
    // source and scope after interruptions, die evidence, applicable AC,
    // complete use history and unique grant. Commit use, grant and event
    // together. Invalidated responses use ordinary cancellation, no refund.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeEquipmentResponseSettleRequest request);
}

public sealed partial class NativeEquipmentQualifications
{
    private static string ResponseSource(NativeEquipmentResponseKind kind) => kind switch
    {
        NativeEquipmentResponseKind.Parry => "trait.equipment.parry",
        NativeEquipmentResponseKind.Block => "ordinary-block",
        NativeEquipmentResponseKind.Interception => "trait.equipment.interception",
        _ => ""
    };

    private NativeEquipmentDefenseCandidate ResolveEquipmentResponse(NativeCombatActivityState actor,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeGrappleState grapples, NativeEquipmentResponseSource equipment,
        NativeDefensiveResponseRequest response, INativeEquipmentResponseAuthority authority)
    {
        NativeEquipmentDefenseCandidate Fail(string status) => new(status);
        if (equipment is not { Source: { } source, Context: { } context, Occupation: { } occupation,
                EquippedAndPhysicalStateVerified: true } ||
            !Enum.IsDefined(equipment.Kind) || response is null ||
            actor.EncounterId != response.EncounterId || response.ReactorId != actor.ActorId ||
            context.ActorId != actor.ActorId || context.AttackerId != response.AttackerId ||
            context.AttackEventId != response.AttackEventId || context.ProtectedTargetId != response.ProtectedTargetId ||
            context.EventId != response.ResponseEventId || response.SourceId != ResponseSource(equipment.Kind) ||
            response.EquipmentOccurrenceId != item.HoldingId ||
            occupation.EncounterId != actor.EncounterId || occupation.ActorId != actor.ActorId ||
            occupation.EventId != response.ResponseEventId ||
            occupation.HoldingIds is not { Count: 1 } || occupation.HoldingIds[0] != item.HoldingId ||
            occupation.LimbIds is null || occupation.LimbIds.Count != source.HandsUsed)
            return Fail("invalid-input");
        bool parry = equipment.Kind == NativeEquipmentResponseKind.Parry;
        if (parry ? response.Kind != NativeDefensiveEffectKind.AttackArmorClass ||
                context.Window != NativeEquipmentDefenseWindow.IncomingAttackBeforeOutcome ||
                context.ShieldAcBonus is not null || equipment.BaseShieldStatisticsVerified ||
                equipment.ActualShieldStatistics is not null
            : response.Kind != NativeDefensiveEffectKind.FlatDamageReduction ||
                context.Window != NativeEquipmentDefenseWindow.PhysicalWeaponHitBeforeDamage)
            return Fail("invalid-input");
        if (!parry)
        {
            var shield = ResolveVerifiedShieldDefense(projection, item, source, true,
                equipment.BaseShieldStatisticsVerified, equipment.ActualShieldStatistics);
            if (shield.Status != "resolved") return Fail(shield.Status);
            if (shield.BlockEligibleByTraining != true) return Fail("qualification-required");
            // The actual applicable contribution (including any suppression
            // or authorized composition) is verified by the defense owner.
            // Never substitute a total AC or automatically use base stats.
            if (context.ShieldAcBonus is null or < 0 || shield.ShieldAcBonus is null)
                return Fail("unresolved-actual-shield-statistics");
        }
        var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, occupation, authority);
        if (available.Status != "resolved") return Fail(available.Status);
        return equipment.Kind switch
        {
            NativeEquipmentResponseKind.Parry => StageOrdinaryEquipmentDefense(projection, item, source,
                NativeEquipmentOrdinaryDefense.Parry, context),
            NativeEquipmentResponseKind.Block => StageOrdinaryEquipmentDefense(projection, item, source,
                NativeEquipmentOrdinaryDefense.Block, context),
            _ => StageDefensiveMastery(projection, item, source, "trait.equipment.interception", context)
        };
    }

    internal NativeEquipmentResponsePlan BeginEquipmentResponse(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeEquipmentResponseBeginRequest request, INativeEquipmentResponseAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentResponsePlan Fail(string status, string reason) => new(status, Reason: reason);
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            request.Response is not { } response || request.Equipment is not { } equipment)
            return Fail("invalid-input", "Exact current response and source required.");
        if (response.ExpectedActivityRevision != actor.Revision || response.ExpectedEventRevision != events.Revision)
            return Fail("stale-revision", "Current event or activity state changed.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, grapples, request))
            return Fail("unauthorized", "Actual defensive source, trigger and applicable contribution not verified.");
        var candidate = ResolveEquipmentResponse(actor, projection, item, grapples, equipment, response, authority);
        if (candidate.Status != "staged" || candidate.RequiredActivity != "reaction")
            return Fail(candidate.Status, "Equipment response unavailable.");
        var started = NativeDefensiveResponseResolution.Begin(events, actor, response, authority);
        if (started.Status != "resolved" || started.Pending is null || started.Events is null || started.Activity is null)
            return Fail(started.Status, started.Reason ?? "Reaction commitment rejected.");
        return new("resolved", started.Activity, started.Events,
            new(started.Pending, equipment.Kind, equipment.Source, equipment.Context, candidate));
    }

    internal NativeEquipmentResponsePlan SettleEquipmentResponse(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeEquipmentResponseSettleRequest request, INativeEquipmentResponseAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentResponsePlan Fail(string status, string reason) => new(status, Reason: reason);
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            request.Pending is not { Pending: { Request: { } response }, Context: { } original,
                Candidate: { Status: "staged", RequiredActivity: "reaction" } committed } pending ||
            request.Equipment is not { Context: { } current } equipment ||
            equipment.Kind != pending.Kind || equipment.Source != pending.Source ||
            (current with { CommittedUses = original.CommittedUses }) != original ||
            committed.HoldingId != item.HoldingId || committed.HoldingRevision != item.Revision ||
            !ValidId(request.CommandId) || !ValidId(request.EvidenceId) ||
            request.CommandId == request.EvidenceId)
            return Fail("invalid-input", "Exact pending response and unchanged selected source required.");
        if (request.ExpectedActivityRevision != actor.Revision || request.ExpectedEventRevision != events.Revision)
            return Fail("stale-revision", "Current activity or event changed.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, grapples, request))
            return Fail("unauthorized", "Actual pending payment, current source and roll evidence not verified.");
        var candidate = ResolveEquipmentResponse(actor, projection, item, grapples, equipment, response, authority);
        if (candidate.Status != "staged")
            return Fail(candidate.Status, "Current equipment response unavailable.");
        if (candidate != committed || candidate.Amount is not int amount)
            return Fail("reevaluation-required", "Response source or applicable magnitude changed.");
        if (candidate.Effect == NativeEquipmentDefenseEffect.ReactionArmorClass)
        {
            // The exact candidate was restaged from the current authored
            // Parry or Quick Parry component above; do not repeat its amount.
            if (request.DieFace is not null || candidate.DieSides is not null || amount <= 0)
                return Fail("invalid-input", "Parry uses its authored flat AC, no die.");
        }
        else if (candidate.Effect == NativeEquipmentDefenseEffect.ReactionFlatReduction)
        {
            if (candidate.DieSides is not int sides || request.DieFace is not int die ||
                NativeTraitActivityDefenseEffects.BlockReduction(amount, sides, die) is not int reduction)
                return Fail("invalid-input", "Exact eligible Block die and applicable shield AC required.");
            amount = reduction;
        }
        else return Fail("invalid-input", "Only paid reactive effects can settle here.");
        var settled = NativeDefensiveResponseResolution.Settle(events, pending.Pending,
            new(request.CommandId, events.Revision, request.EvidenceId, amount), authority);
        if (settled.Status != "resolved" || settled.Events is null || settled.Grant is null)
            return Fail(settled.Status, settled.Reason ?? "Response settlement rejected.");
        return new("resolved", actor, settled.Events, Grant: settled.Grant, Use: candidate.Use, DieFace: request.DieFace);
    }
}
