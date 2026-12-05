using RulesCore.Content;

namespace RulesCore.Mechanics;

// One actual ordinary projectile release, committed before hit settlement.
// Its receipt is retained by the existing event/inventory owner. Neither
// a missed attack nor a later rejected consequence repeats expenditure.
internal sealed record NativeProjectileReleaseRequest(string TargetId,
    NativeStandardEquipmentAttackRequest Source, NativeEquipmentAmmunitionContext Ammunition,
    NativeCombatActivityCommand Commitment, NativeCombatEventCommand Checkpoint,
    NativeGrappleEquipmentUse Occupation, bool UseSpeedLoader = false, bool UseSteadyLoader = false);
internal sealed record NativeProjectileReleaseReceipt(string EncounterId, string ActorId,
    string AttackEventId, string SourceId, string TargetId, string ReleaseEvidenceId,
    string ReleaseCommandId, string ProfileId, string Defense, string DamageType,
    NativeEquipmentAmmunitionCandidate Ammunition);
internal sealed record NativeProjectileReleasePlan(string Status,
    NativeCombatActivityState? Activity = null, NativeCombatEventState? Events = null,
    NativeProjectileReleaseReceipt? Receipt = null, string? Reason = null);
internal sealed record NativeProjectileHitRequest(NativeProjectileReleaseReceipt Release,
    long ExpectedActivityRevision, NativeVerifiedCombatAttackRequest Attack,
    NativeCombatEventCommand Resolution, NativeCombatHealthSettlementRequest? Damage = null);
internal sealed record NativeProjectileHitPlan(string Status,
    NativeCombatEventState? Events = null, NativeVerifiedCombatAttackResult? Attack = null,
    NativeCombatHealthSettlementPlan? Damage = null, Guid? ConsumedReleaseOperationId = null,
    string? Reason = null);

internal interface INativeEquipmentProjectileAuthority : INativeGrappleEquipmentAuthority,
    INativeCombatHealthSettlementAuthority, INativeCombatEventAuthority
{
    // Verify exact actual loaded state/supply and grip, complete current
    // occupation facts, logical refresh, ordinary attack entitlement,
    // selected source and target, range, cover and physical release
    // prerequisites; no observed hit/roll yet. Commit ammunition, activity,
    // event and unique release receipt atomically at the owning checkpoint.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeProjectileReleaseRequest request, NativeEquipmentAmmunitionCandidate ammunition);

    // Verify the actual committed, still-unconsumed release receipt (not a
    // staged candidate), current target/roll and source snapshot at release,
    // complete ranged modifiers, damage composition and dependent effects.
    // The projectile has already left the source; do not require the item
    // still be held or consume ammunition/payment again. Commit the terminal
    // result and receipt consumption exactly once.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeProjectileHitRequest request);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativeProjectileReleasePlan PlanProjectileRelease(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeProjectileReleaseRequest request, INativeEquipmentProjectileAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeProjectileReleasePlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            actor.EncounterId != grapples.EncounterId || !ValidId(r.TargetId) || r.TargetId == actor.ActorId ||
            r.Source is not { DistanceFeet: >= 0 } ||
            r.Commitment is not { Kind: NativeCombatActivityKind.IndividualAttack,
                Payment: NativeCombatPayment.AttackSlot } pay ||
            pay.EncounterId != actor.EncounterId || pay.ActorId != actor.ActorId ||
            pay.TurnId != actor.TurnId || !ValidId(pay.AttackSequenceId) ||
            !ValidId(pay.EventId) || !ValidId(pay.SourceId) ||
            pay.OffensiveProcedureId is not null || pay.OffensiveTargetId is not null ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Provisional } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || checkpoint.ActivityId != pay.EventId ||
            !ValidId(checkpoint.CommandId) || !ValidId(checkpoint.EvidenceId) ||
            new[] { pay.EventId, checkpoint.CommandId, checkpoint.EvidenceId }.Distinct(StringComparer.Ordinal).Count() != 3 ||
            r.Ammunition is not { } context || context.ActorId != actor.ActorId ||
            context.AttackEventId != pay.EventId ||
            r.Occupation is not { } occupation || occupation.EncounterId != actor.EncounterId ||
            occupation.EventId != pay.EventId || occupation.ActorId != actor.ActorId ||
            occupation.HoldingIds is null || !occupation.HoldingIds.Contains(item.HoldingId, StringComparer.Ordinal) ||
            occupation.LimbIds is null || occupation.LimbIds.Count < r.Source.HandsUsed)
            return Fail("invalid-input", "Exact ordinary paid projectile release and occupation evidence required.");
        if (actor.Revision != pay.ExpectedRevision || events.Revision != checkpoint.ExpectedRevision)
            return Fail("stale-revision", "Activity or event state changed.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.Before } frame ||
            frame.Opening.ActivityId != pay.EventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != pay.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity)
            return Fail("invalid-timing", "Release only in the exact unresolved Before window.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted attack first.");

        var selected = ResolveVerifiedItemAttackProfile(projection, item, r.Source);
        if (selected.Status != "resolved" || selected.Profile is not { } profile)
            return Fail(selected.Status, "Current projectile profile unavailable.");
        if (profile.Delivery != "projectile" || profile.Ammunition is null ||
            profile.EffectTraitId is not null || profile.ProfileId is not { } profileId ||
            profile.DamageType is not { } damageType || profile.Defense is not ("normal" or "touch"))
            return Fail("adjudication-required", "Use a specialized nonordinary delivery receiver.");
        if (profile.DistanceBand != "normal")
            return Fail("adjudication-required", "Long-range roll modifier receiving is not integrated here.");
        var ammunition = StageAmmunition(projection, item, r.Source, context,
            r.UseSpeedLoader ? NativeEquipmentAmmunitionOperation.SpeedLoadAndFire :
                NativeEquipmentAmmunitionOperation.Fire, useSteadyLoader: r.UseSteadyLoader);
        if (ammunition.Status != "staged" || ammunition.Before is null || ammunition.After is null ||
            ammunition.ProjectilesExpended <= 0 || !ammunition.RequiresAttackCommitment ||
            ammunition.AttackEventId != pay.EventId || ammunition.ProfileId != profileId)
            return Fail(ammunition.Status == "staged" ? "invalid-input" : ammunition.Status,
                "Exact ordinary projectile expenditure unavailable.");
        if (ammunition.SupplyBefore is { } supply &&
            !occupation.HoldingIds.Contains(supply.HoldingId, StringComparer.Ordinal))
            return Fail("invalid-input", "Include the actual ammunition supply in occupation evidence.");
        var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, occupation, authority);
        if (available.Status != "resolved")
            return Fail(available.Status, available.Reason ?? "Required equipment or limbs unavailable.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, grapples, r, ammunition))
            return Fail("unauthorized", "Actual source, release and complete expenditure not verified.");
        var committed = NativeCombatCommitmentResolution.Plan(actor, events, pay, checkpoint, authority, authority);
        if (committed.Status != "resolved" || committed.Activity is null || committed.Events is null)
            return Fail(committed.Status, committed.Reason ?? "Ordinary attack commitment rejected.");
        return new("resolved", committed.Activity, committed.Events,
            new(actor.EncounterId, actor.ActorId, pay.EventId, pay.SourceId, r.TargetId,
                checkpoint.EvidenceId!, checkpoint.CommandId, profileId, profile.Defense, damageType, ammunition));
    }

    internal NativeProjectileHitPlan PlanProjectileHit(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeProjectileHitRequest request, INativeEquipmentProjectileAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(magic);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeProjectileHitPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || !NativeHealthResolution.Valid(health) ||
            !NativeMagicalPersistence.Valid(magic) || actor.EncounterId != events.EncounterId ||
            r.Release is not { } release || release.EncounterId != actor.EncounterId ||
            release.ActorId != actor.ActorId || !ValidId(release.AttackEventId) || !ValidId(release.SourceId) ||
            !ValidId(release.TargetId) || release.TargetId == actor.ActorId || !ValidId(release.ProfileId) ||
            !ValidId(release.ReleaseEvidenceId) || !ValidId(release.ReleaseCommandId) || !ValidId(release.DamageType) ||
            release.Defense is not ("normal" or "touch") ||
            release.Ammunition is not { Status: "staged", ProjectilesExpended: > 0,
                RequiresAttackCommitment: true, Before: { }, After: { } } ammunition ||
            ammunition.OperationId == Guid.Empty || ammunition.ActorId != release.ActorId ||
            ammunition.AttackEventId != release.AttackEventId || ammunition.ProfileId != release.ProfileId ||
            r.Attack is not { } attack || attack.EncounterId != actor.EncounterId ||
            attack.EventId != release.AttackEventId || attack.AttackerId != actor.ActorId ||
            attack.DefenderId != release.TargetId || attack.SourceId != release.SourceId ||
            attack.AttackKind != "ranged" || attack.Training?.Kind != NativeCombatAttackSourceKind.Weapon ||
            attack.OffensiveGrant is not null ||
            (release.Defense == "normal" ? attack.DefenseProfile != NativeDefenseProfile.Normal :
                attack.DefenseProfile != NativeDefenseProfile.Touch) ||
            r.Resolution is not { Operation: NativeCombatEventOperation.Resolve, Outcome: NativeCombatEventOutcome.Completed } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || checkpoint.ActivityId != release.AttackEventId ||
            !ValidId(checkpoint.CommandId))
            return Fail("invalid-input", "Exact committed projectile release and matching attack required.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != checkpoint.ExpectedRevision)
            return Fail("stale-revision", "Activity or event state changed.");
        if (magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint ||
            attack.RulesetId != catalog.RulesetId || attack.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During } frame ||
            frame.Opening.ActivityId != release.AttackEventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != release.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity)
            return Fail("invalid-timing", "Only the exact released unresolved projectile attack can settle.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted attack before outcome settlement.");
        // A later authorized provisional checkpoint may replace the release
        // evidence (e.g. before damage). The owner retains the actual release
        // receipt independently of the event's latest provisional evidence.
        var receipts = new HashSet<string>(StringComparer.Ordinal);
        if (new[] { release.AttackEventId, release.ReleaseCommandId, release.ReleaseEvidenceId,
                checkpoint.CommandId }.Any(x => !receipts.Add(x)))
            return Fail("invalid-input", "Distinct release and resolution receipts required.");
        if (!authority.Authorizes(catalog, actor, events, health, magic, r))
            return Fail("unauthorized", "Actual committed release and complete hit consequences not verified.");
        var rolled = NativeVerifiedCombatAttack.Resolve(catalog, attack, authority);
        if (rolled.Status is not ("resolved" or "critical-resolution-required") || rolled.Attack?.Hit is not bool hit)
            return Fail(rolled.Status, rolled.Reason ?? "Attack unresolved.");
        NativeCombatHealthSettlementPlan? damage = null;
        if (hit)
        {
            if (r.Damage is not { Damage: { } d })
                return Fail("damage-required", "Receive exact verified hit damage.");
            if (d.Origin != NativeDamageOriginKind.Attack || d.Attack != attack ||
                !ValidId(d.EventId) || !receipts.Add(d.EventId))
                return Fail("invalid-input", "Damage must match the released attack and use a distinct receipt.");
            damage = NativeCombatHealthSettlement.PlanDamage(catalog, health, magic, r.Damage, authority);
            if (damage.Status != "resolved" || damage.Health is null || damage.Magic is null)
                return Fail(damage.Status, damage.Reason ?? "Hit consequences unresolved.");
        }
        else
        {
            if (rolled.Status != "resolved")
                return Fail("critical-resolution-required", "Critical failure requires separate settlement.");
            if (r.Damage is not null)
                return Fail("invalid-input", "A missed projectile does not authorize hit damage.");
        }
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Projectile completion rejected.");
        return new("resolved", advanced.State, rolled, damage, ammunition.OperationId);
    }
}
