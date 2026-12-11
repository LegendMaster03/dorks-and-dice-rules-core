using RulesCore.Content;

namespace RulesCore.Mechanics;

internal enum NativeEquipmentMasteryPhase : byte
{
    BeforeAttackEligibility, BeforeAttackRoll, HitBeforeMitigation,
    SettledDamagingHit, SettledOrdinaryMiss, BeforeFocusedAttack, BeforeManeuverEligibility
}

public enum NativeEquipmentMasteryEffect : byte
{
    PushContest, PullContest, TripContest, DisarmContest,
    SpeedReduction, NextAttackDisadvantage, NextAttackAgainstTargetAdvantage,
    NextPhysicalCheckDisadvantage, MissDamage, FlatReductionBypass,
    CriticalThreshold, ReachExtension, FocusedAttackAdvantage, SupplementalCriticalDie, HalfSpeed, PreventReactions, PreventVoluntaryMovement,
    NextAttackDisadvantageUntilVoluntaryDeparture
}

internal enum NativeEquipmentMasteryDeadline : byte
{
    None, WielderNextStart, WielderNextEnd, WielderCurrentEnd
}

// Trusted encounter evidence. The host verifies the actor, actual target,
// event phase, source holding/profile revision, triggering result, geometry,
// and complete actor-wide use history. No public request accepts this record.
// DamagingHit is the owning procedure's verified trigger, not an inference
// from a hit, a pre-mitigation total or ordinary HP loss.
internal sealed record NativeEquipmentMasteryContext(
    string ActorId, string TurnRefreshId, Guid OperationId,
    string EventId, string? OriginatingAttackId, string? TargetId,
    NativeEquipmentMasteryPhase Phase,
    bool SourceEventAndEligibilityVerified,
    IReadOnlyList<NativeEquipmentMasteryUse>? CommittedUses,
    bool ConstituentAttack = false,
    int? GoverningAbilityModifier = null,
    int? ExistingCriticalThreshold = null,
    bool QualifyingCritical = false,
    string? EligibleHeldTargetItemId = null);

internal sealed record NativeEquipmentMasteryCandidate(
    string Status, NativeEquipmentMasteryUse? Use = null,
    NativeEquipmentMasteryEffect? Effect = null, string? TargetId = null,
    int? Magnitude = null, string? DamageType = null,
    NativeEquipmentMasteryDeadline Deadline = NativeEquipmentMasteryDeadline.None,
    string? RequiredActivity = null, string? TargetItemId = null,
    string? ProfileId = null);

public sealed partial class NativeEquipmentQualifications
{
    /// <summary>Resolve approved foundational riders and selected precision
    /// effects from a live item reference. The returned candidate is not a
    /// condition, contest success, attack, paid activity or committed use.
    /// The shared combat owner must bind the actual event and deadline, pay
    /// any required cost, and settle the effect and usage receipt together.
    /// </summary>
    internal NativeEquipmentMasteryCandidate StageMastery(
        NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeStandardEquipmentAttackRequest request,
        string traitId, NativeEquipmentMasteryContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(request);
        NativeEquipmentMasteryCandidate Fail(string status) => new(status);
        if (!context.SourceEventAndEligibilityVerified || request.DistanceFeet is < 0 ||
            !ValidId(context.ActorId) ||
            !ValidId(context.TurnRefreshId) || !ValidId(context.EventId) ||
            context.OperationId == Guid.Empty || !Enum.IsDefined(context.Phase) ||
            !ValidId(traitId) || !catalog.TryGetById(traitId, out var trait) ||
            trait?.Category != "trait" || Text(trait.Definition, "traitCategory") != "equipment-mastery")
            return Fail("invalid-mastery-context");

        // Long Tether is declared before reach eligibility. Do not use the
        // unextended range check to reject the declared extension. Focused
        // Strike is preparation, not a selected attack against a target.
        var sourceRequest = context.Phase is NativeEquipmentMasteryPhase.BeforeAttackEligibility or
            NativeEquipmentMasteryPhase.BeforeFocusedAttack or NativeEquipmentMasteryPhase.BeforeManeuverEligibility
            ? request with { DistanceFeet = null } : request;
        var resolved = ResolveVerifiedItemAttackProfile(projection, item, sourceRequest);
        if (resolved.Profile is not { } profile)
            return Fail(resolved.Status);
        // A non-damaging control attack may be the subject of Focused
        // Strike preparation. This does not resolve or authorize Entangle.
        bool controlPreparation = traitId == "trait.equipment.focused-strike" &&
            context.Phase == NativeEquipmentMasteryPhase.BeforeFocusedAttack &&
            resolved.Status == "control-effect-integration-pending" && profile.EffectTraitId is not null;
        // Reuse an already committed, exact attack-scoped reach extension.
        // The standard profile remains unextended; later effects must not
        // reject an otherwise verified attack merely for using Long Tether.
        bool extendedReach = resolved.Status == "out-of-range" && profile.Delivery == "melee" &&
            profile.ReachFeet is decimal reach && request.DistanceFeet is decimal distance &&
            distance > reach && NativeTraitSpatialEffects.WithinExtendedReach(catalog, reach, distance) &&
            context.CommittedUses?.Any(x => x is not null && x.TraitId == "trait.equipment.long-tether" &&
                x.ActorId == context.ActorId && x.OriginatingAttackId == context.OriginatingAttackId &&
                x.OriginatingAttackId is not null && x.HoldingId == item.HoldingId &&
                x.HoldingRevision == item.Revision && x.ProfileId == profile.ProfileId) == true;
        if (resolved.Status != "resolved" && !controlPreparation && !extendedReach)
            return Fail(resolved.Status);
        if (extendedReach)
        {
            // An out-of-range result can mask an unresolved special procedure.
            // Remove only the distance check and preserve every other guard.
            var unbounded = ResolveVerifiedItemAttackProfile(projection, item,
                sourceRequest with { DistanceFeet = null });
            if (unbounded.Status != "resolved") return Fail(unbounded.Status);
        }
        if (profile.Training?.Traits.Traits.Any(t =>
            t.TraitId == traitId && t.Status == "available") != true)
            return Fail("mastery-trait-unavailable");

        if (NativeTraitRollMode.Supports(traitId) &&
            !NativeTraitRollMode.TryRead(catalog, traitId, out _))
            return Fail("mastery-effect-unresolved");

        const string prefix = "trait.equipment.";
        if (!traitId.StartsWith(prefix, StringComparison.Ordinal)) return Fail("mastery-adapter-pending");
        var name = traitId[prefix.Length..];
        bool rider = name is "push" or "pull" or "topple" or "slow" or "sap" or "vex" or
            "graze" or "disarming-strike" or "concussive-blow" or "weak-spot";
        bool once = rider || name == "deadeye";
        if (rider && context.ConstituentAttack) return Fail("mastery-rider-suppressed");
        bool tetherManeuver = name == "long-tether" &&
            context.Phase == NativeEquipmentMasteryPhase.BeforeManeuverEligibility;
        if (name != "focused-strike" &&
            ((!tetherManeuver && !ValidId(context.OriginatingAttackId)) || !ValidId(context.TargetId)))
            return Fail("mastery-attack-evidence-required");

        var use = new NativeEquipmentMasteryUse(context.OperationId, context.ActorId,
            context.TurnRefreshId, traitId, context.EventId, item.HoldingId, item.Revision,
            context.OriginatingAttackId, rider, once, ProfileId: profile.ProfileId);
        var usage = NativeEquipmentMasteryUsage.Check(use, context.CommittedUses);
        if (usage != "available") return Fail(usage);

        bool damaging = context.Phase == NativeEquipmentMasteryPhase.SettledDamagingHit &&
            profile.DamageType is not null && (profile.Dice is not null || profile.FlatDamage is not null);
        bool melee = profile.Delivery == "melee";
        NativeEquipmentMasteryCandidate Stage(NativeEquipmentMasteryEffect effect,
            string? target, int? magnitude = null, string? damageType = null,
            NativeEquipmentMasteryDeadline deadline = NativeEquipmentMasteryDeadline.None,
            string? activity = null, string? targetItem = null) =>
            new("staged", use, effect, target, magnitude, damageType, deadline,
                activity, targetItem, profile.ProfileId);

        switch (name)
        {
            case "push" when damaging && melee:
                return NativeTraitSpatialEffects.Feet(catalog, traitId, "push") is int pushFeet
                    ? Stage(NativeEquipmentMasteryEffect.PushContest, context.TargetId, pushFeet)
                    : Fail("mastery-effect-unresolved");
            case "pull" when damaging && melee &&
                GroupCovers("equipment.group.weapon.flexible", request.EquipmentTypeId) == true:
                return NativeTraitSpatialEffects.Feet(catalog, traitId, "pull") is int pullFeet
                    ? Stage(NativeEquipmentMasteryEffect.PullContest, context.TargetId, pullFeet)
                    : Fail("mastery-effect-unresolved");
            case "topple" when damaging && melee:
                return Stage(NativeEquipmentMasteryEffect.TripContest, context.TargetId);
            case "disarming-strike" when damaging && melee && ValidId(context.EligibleHeldTargetItemId):
                return Stage(NativeEquipmentMasteryEffect.DisarmContest, context.TargetId,
                    targetItem: context.EligibleHeldTargetItemId);
            case "slow" when damaging:
                if (!NativeMovementSpeedTrait.TryRead(catalog, traitId, out var speedEffect))
                    return Fail("mastery-effect-unresolved");
                return Stage(NativeEquipmentMasteryEffect.SpeedReduction, context.TargetId, (int)speedEffect.Value,
                    deadline: NativeEquipmentMasteryDeadline.WielderNextStart);
            case "sap" when damaging:
                return Stage(NativeEquipmentMasteryEffect.NextAttackDisadvantage, context.TargetId,
                    deadline: NativeEquipmentMasteryDeadline.WielderNextStart);
            case "vex" when damaging:
                // TargetId is the restriction on the wielder's next attack,
                // not the recipient of the Advantage grant.
                return Stage(NativeEquipmentMasteryEffect.NextAttackAgainstTargetAdvantage,
                    context.TargetId, deadline: NativeEquipmentMasteryDeadline.WielderNextEnd);
            case "concussive-blow" when damaging && profile.DamageType == "bludgeoning":
                return Stage(NativeEquipmentMasteryEffect.NextPhysicalCheckDisadvantage,
                    context.TargetId, deadline: NativeEquipmentMasteryDeadline.WielderNextStart);
            case "graze" when context.Phase == NativeEquipmentMasteryPhase.SettledOrdinaryMiss &&
                profile.DamageType is not null && context.GoverningAbilityModifier is > 0:
                return NativeTraitAttackEffects.OrdinaryMissDamage(catalog, traitId,
                    context.GoverningAbilityModifier.Value) is int missDamage
                    ? Stage(NativeEquipmentMasteryEffect.MissDamage, context.TargetId, missDamage, profile.DamageType)
                    : Fail("mastery-effect-unresolved");
            case "weak-spot" when context.Phase == NativeEquipmentMasteryPhase.HitBeforeMitigation &&
                profile.DamageType is not null:
                return NativeTraitAttackEffects.FlatBypassLimit(catalog, traitId) is int bypass
                    ? Stage(NativeEquipmentMasteryEffect.FlatReductionBypass, context.TargetId, bypass)
                    : Fail("mastery-effect-unresolved");
            case "deadeye" when context.Phase == NativeEquipmentMasteryPhase.BeforeAttackRoll &&
                context.ExistingCriticalThreshold is >= 2 and <= 20:
                return NativeTraitAttackEffects.CriticalThreshold(catalog, traitId,
                    context.ExistingCriticalThreshold.Value) is int threshold
                    ? Stage(NativeEquipmentMasteryEffect.CriticalThreshold, context.TargetId, threshold)
                    : Fail("mastery-effect-unresolved");
            case "long-tether" when (context.Phase is NativeEquipmentMasteryPhase.BeforeAttackEligibility or
                NativeEquipmentMasteryPhase.BeforeManeuverEligibility) && melee &&
                (request.DistanceFeet is null || (profile.ReachFeet is decimal baseReach &&
                    NativeTraitSpatialEffects.WithinExtendedReach(catalog, baseReach, request.DistanceFeet.Value))):
                return NativeTraitSpatialEffects.ReachExtension(catalog) is int extension
                    ? Stage(NativeEquipmentMasteryEffect.ReachExtension, context.TargetId, extension)
                    : Fail("mastery-effect-unresolved");
            case "focused-strike" when context.Phase == NativeEquipmentMasteryPhase.BeforeFocusedAttack:
                return Stage(NativeEquipmentMasteryEffect.FocusedAttackAdvantage, context.ActorId,
                    deadline: NativeEquipmentMasteryDeadline.WielderCurrentEnd, activity: "bonus-action");
            case "vicious-strike" when context.Phase == NativeEquipmentMasteryPhase.HitBeforeMitigation &&
                context.QualifyingCritical && profile.Dice is { } dice && profile.DamageType is not null:
                return NativeTraitAttackEffects.SupplementalDieSides(catalog, traitId, dice.Sides) is int sides
                    ? Stage(NativeEquipmentMasteryEffect.SupplementalCriticalDie, context.TargetId, sides, profile.DamageType)
                    : Fail("mastery-effect-unresolved");
            default:
                return Fail(name is "push" or "pull" or "topple" or "disarming-strike" or
                    "slow" or "sap" or "vex" or "concussive-blow" or "graze" or "weak-spot" or
                    "deadeye" or "long-tether" or "focused-strike" or "vicious-strike"
                    ? "mastery-trigger-inapplicable" : "mastery-adapter-pending");
        }
    }
}
