using RulesCore.Content;

namespace RulesCore.Mechanics;

internal enum NativeEquipmentTechniqueStepKind : byte
{
    Attack, DisplacementContest, TripContest, WeaponGrappleContest, ExcessDamageTransferAttack
}

internal sealed record NativeEquipmentTechniqueTarget(string TargetId, decimal DistanceFeet);
// Evidence supplied by the shared activity owner: the exact distinct ordinary
// opportunities belong to this same current Action, remain unspent, and may
// be committed together. The equipment adapter does not own that budget.
internal sealed record NativeEquipmentOrdinaryAttackCommitment(
    string AttackActionId, IReadOnlyList<string> OpportunityIds, bool Verified);

internal sealed record NativeEquipmentTechniqueStep(
    string TargetId, NativeEquipmentTechniqueStepKind Kind, string ProfileId,
    bool OmitPositiveAbilityDamage = false, int? MaximumDisplacementFeet = null,
    bool SharesPriorProjectile = false, int? IncomingDamageCap = null,
    NativeEquipmentDamageDice? UnescalatedSupplementalDiceOnHit = null, string? SupplementalDamageType = null, bool LongTetherSelected = false);

internal sealed record NativeEquipmentTechniqueContext(
    string ActorId, string TurnRefreshId, Guid OperationId, string EventId,
    bool SourceAndTargetsVerified, IReadOnlyList<NativeEquipmentTechniqueTarget> Targets,
    IReadOnlyList<NativeEquipmentMasteryUse>? CommittedUses,
    bool ConstituentAttack = false, string? OriginatingAttackId = null,
    string? OriginalTargetId = null, bool OriginalHitVerified = false,
    bool AdjacentToOriginalTargetVerified = false, bool AlignedDeliveryVerified = false,
    bool OriginalOrdinaryZeroHpDamageVerified = false, int? ExcessHpDamage = null,
    decimal? DistanceFromOriginalTargetFeet = null,
    NativeEquipmentOrdinaryAttackCommitment? OrdinaryAttackCommitment = null,
    int? LongTetherStepIndex = null);

// RequiredActivity refers to a single existing shared commitment, not an
// Attack Action. ExtraAttackCapacity is never inherited by these steps.
// The host assigns exact child events, rechecks resources/geometry for each
// and suppresses optional riders and recursive advanced activation.
internal sealed record NativeEquipmentTechniqueCandidate(
    string Status, NativeEquipmentMasteryUse? Use = null,
    string? RequiredActivity = null, bool RequiresBonusAction = false,
    IReadOnlyList<NativeEquipmentTechniqueStep>? Steps = null,
    NativeStandardEquipmentAttackRequest? Source = null,
    NativeEquipmentOrdinaryAttackCommitment? OrdinaryAttackCommitment = null, string? Delivery = null);

internal enum NativeEquipmentTechniqueOutcomeEffect : byte
{
    HalfSpeed, PreventReactions, PushContest, PushAndProneContest, WeaponGrappleContest,
    NextAttackDisadvantageUntilVoluntaryDeparture
}

internal sealed record NativeEquipmentTechniqueOutcomeContext(
    string ActorId, string TurnRefreshId, Guid OperationId, string EventId,
    string AttackEventId, string TargetId, int StepIndex,
    bool ExactCommittedPlanAndAttackVerified, bool Hit, bool DamagingHit,
    bool FirstBatteryHitVerified, IReadOnlyList<NativeEquipmentMasteryUse>? CommittedUses,
    bool OrdinaryMissVerified = false, bool TargetAwareOfAttackVerified = false,
    string? VerifiedTargetFootprintId = null);

internal sealed record NativeEquipmentTechniqueOutcomeCandidate(
    string Status, NativeEquipmentMasteryUse? Use = null,
    NativeEquipmentTechniqueOutcomeEffect? Effect = null, string? TargetId = null,
    int? Magnitude = null, NativeEquipmentMasteryDeadline Deadline = NativeEquipmentMasteryDeadline.None,
    string? ReleaseFootprintId = null);

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentTechniqueCandidate StageAdvancedMastery(
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeStandardEquipmentAttackRequest source, string traitId,
        NativeEquipmentTechniqueContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(source);
        NativeEquipmentTechniqueCandidate Fail(string status) => new(status);
        if (!context.SourceAndTargetsVerified || !ValidId(context.ActorId) ||
            !ValidId(context.TurnRefreshId) || !ValidId(context.EventId) ||
            context.OperationId == Guid.Empty || !ValidId(traitId) ||
            !catalog.TryGetById(traitId, out var trait) || trait?.Category != "trait" ||
            Text(trait.Definition, "traitCategory") != "equipment-mastery" ||
            context.Targets is not { Count: >= 1 and <= 3 } ||
            context.Targets.Any(t => t is null || !ValidId(t.TargetId) ||
                t.TargetId == context.ActorId || t.DistanceFeet < 0))
            return Fail("invalid-technique-context");
        if (context.ConstituentAttack) return Fail("mastery-recursion-suppressed");

        const string prefix = "trait.equipment.";
        if (!traitId.StartsWith(prefix, StringComparison.Ordinal)) return Fail("mastery-adapter-pending");
        var name = traitId[prefix.Length..];
        bool rider = name is "cleave" or "heavy-cleave";
        if (rider && (!context.OriginalHitVerified || !ValidId(context.OriginatingAttackId) ||
            !ValidId(context.OriginalTargetId) ||
            (name == "cleave" ? context.DistanceFromOriginalTargetFeet is not (>= 0 and <= 5) :
                !context.AdjacentToOriginalTargetVerified) ||
            context.Targets.Count != 1 || context.Targets[0].TargetId == context.OriginalTargetId))
            return Fail("mastery-trigger-inapplicable");
        if (!rider && (context.OriginatingAttackId is not null || context.OriginalTargetId is not null))
            return Fail("invalid-technique-context");

        var selected = ResolveVerifiedItemAttackProfile(projection, item, source with { DistanceFeet = null });
        if (selected.Status != "resolved" || selected.Profile is not { } profile)
            return Fail(selected.Status);
        if (profile.Training?.Traits.Traits.Any(t => t.TraitId == traitId && t.Status == "available") != true)
            return Fail("mastery-trait-unavailable");
        if (profile.ProfileId is not { } profileId) return Fail("unresolved-attack-profile");
        bool melee = profile.Delivery == "melee";
        bool projectile = profile.Delivery == "projectile";
        bool damage = profile.DamageType is not null && (profile.Dice is not null || profile.FlatDamage is not null);
        if (context.LongTetherStepIndex is int extended &&
            (extended < 0 || extended >= context.Targets.Count || !melee ||
             profile.ReachFeet is null ||
             profile.Training?.Traits.Traits.Any(t => t.TraitId == LongTetherTrait && t.Status == "available") != true))
            return Fail("mastery-trait-unavailable");
        bool withinReach = profile.ReachFeet is decimal reach &&
            context.Targets.Select((t, i) => t.DistanceFeet <= reach ||
                (context.LongTetherStepIndex == i && NativeTraitSpatialEffects.WithinExtendedReach(catalog, reach, t.DistanceFeet))).All(x => x);
        bool withinNormal = profile.NormalRangeFeet is decimal normal &&
            context.Targets.All(t => t.DistanceFeet <= normal);
        bool withinRange = melee ? withinReach : profile.MaximumRangeFeet is decimal maximum &&
            context.Targets.All(t => t.DistanceFeet <= maximum);
        int count = context.Targets.Count;
        bool distinct = context.Targets.Select(t => t.TargetId).Distinct(StringComparer.Ordinal).Count() == count;

        string? activity = "replace-attack";
        bool bonus = false;
        NativeEquipmentTechniqueStepKind kind = NativeEquipmentTechniqueStepKind.Attack;
        int? displacement = null, cap = null;
        int omitAfter = int.MaxValue;
        bool sharedProjectile = false;
        NativeEquipmentDamageDice? supplemental = null;
        NativeEquipmentOrdinaryAttackCommitment? commitment = null;
        bool VerifyOrdinaryCommitment(int count) =>
            context.OrdinaryAttackCommitment is { Verified: true } payment &&
            ValidId(payment.AttackActionId) && payment.OpportunityIds is { } ids &&
            ids.Count == count && ids.All(ValidId) &&
            ids.Distinct(StringComparer.Ordinal).Count() == count;
        switch (name)
        {
            case "concentrated-shot" when projectile && damage && withinRange && count == 1 &&
                profile.Dice is { } dice && VerifyOrdinaryCommitment(2):
                supplemental = dice;
                commitment = context.OrdinaryAttackCommitment;
                activity = "replace-two-ordinary-attacks";
                break;
            case "suppressive-shot" when projectile && damage && withinNormal && count == 1 &&
                VerifyOrdinaryCommitment(1):
                commitment = context.OrdinaryAttackCommitment;
                break;
            case "battery-strike" when melee && damage && withinReach && count == 2 && !distinct:
                bonus = true;
                break;
            case "flurry" when damage && withinRange && count == 3 &&
                profile.Handling?.Handling == NativeEquipmentHandlingCategory.Light:
                bonus = true;
                omitAfter = 0;
                break;
            case "hail-of-ammunition" when projectile && damage && withinNormal && distinct:
                activity = "action";
                break;
            case "piercing-shot" when projectile && damage && withinNormal && distinct && count <= 2 &&
                (count == 1 || context.AlignedDeliveryVerified) && profile.Ammunition is { } ammo &&
                Number(ammo, "perAttack") == 1:
                omitAfter = 0;
                sharedProjectile = true;
                break;
            case "whirling-strike" when melee && damage && withinReach && distinct:
                activity = "action";
                break;
            case "shockwave" when melee && withinReach && distinct:
                activity = "action";
                kind = NativeEquipmentTechniqueStepKind.DisplacementContest;
                displacement = NativeTraitSpatialEffects.Feet(catalog, traitId, "push");
                if (displacement is null) return Fail("mastery-effect-unresolved");
                break;
            case "sweeping-trip" when melee && withinReach && distinct:
                activity = "action";
                kind = NativeEquipmentTechniqueStepKind.TripContest;
                break;
            case "hamstring" or "reeling-blow" when damage && withinRange && count == 1:
                if (name == "hamstring" && !NativeMovementSpeedTrait.TryRead(catalog, traitId, out _) ||
                    name == "reeling-blow" && NativeTraitActivityDefenseEffects.Restriction(catalog, traitId) !=
                        NativeEquipmentTimedUseKind.Reaction)
                    return Fail("mastery-effect-unresolved");
                break;
            case "skewer" when melee && profile.DamageType == "piercing" && damage && withinReach && count == 1:
                break;
            case "shield-slam" when CategoryOf(source.EquipmentTypeId) == "shield" &&
                melee && damage && withinReach && count == 1:
                break;
            case "wrap" when melee && withinReach && count == 1 &&
                GroupCovers("equipment.group.weapon.flexible", source.EquipmentTypeId) == true:
                kind = NativeEquipmentTechniqueStepKind.WeaponGrappleContest;
                break;
            case "cleave" when melee && damage && withinReach:
                activity = null;
                omitAfter = -1;
                break;
            case "heavy-cleave" when melee && damage && withinReach &&
                context.OriginalOrdinaryZeroHpDamageVerified && context.ExcessHpDamage is > 0:
                activity = null;
                kind = NativeEquipmentTechniqueStepKind.ExcessDamageTransferAttack;
                cap = context.ExcessHpDamage;
                break;
            default:
                return Fail("mastery-technique-trigger-inapplicable");
        }

        // All advanced techniques here are once per refresh; Cleave and
        // Heavy Cleave additionally share the optional rider limit.
        var use = new NativeEquipmentMasteryUse(context.OperationId, context.ActorId,
            context.TurnRefreshId, traitId, context.EventId, item.HoldingId, item.Revision,
            context.OriginatingAttackId, rider, OncePerRefresh: true, ProfileId: profileId);
        var usage = NativeEquipmentMasteryUsage.Check(use, context.CommittedUses);
        if (usage != "available") return Fail(usage);
        var steps = context.Targets.Select((t, i) => new NativeEquipmentTechniqueStep(
            t.TargetId, kind, profileId, i > omitAfter, displacement,
            sharedProjectile && i > 0, cap, supplemental,
            supplemental is not null ? profile.DamageType : null,
            context.LongTetherStepIndex == i)).ToArray();
        // Preserve the exact declared grip, selected profile, ability and
        // damage choice rather than reselecting defaults at each child.
        var declaredSource = source with { ProfileId = profileId, Ability = profile.GoverningAbility,
            DamageType = profile.DamageType, DistanceFeet = null };
        // Copy the evidence list so the returned plan retains the exact selected costs.
        var payment = commitment is null ? null : commitment with
            { OpportunityIds = Array.AsReadOnly(commitment.OpportunityIds.ToArray()) };
        return new("staged", use, activity, bonus, steps, declaredSource, payment, profile.Delivery);
    }

    // For techniques that modify a constituent outcome, bind the previously
    // committed declaration and exact verified child attack; no new technique
    // activation or rider entitlement. The host preserves the original
    // plan and pays all costs before any constituent attack.
    internal static NativeEquipmentTechniqueOutcomeCandidate StageTechniqueOutcome(
        NativeEquipmentTechniqueCandidate plan, NativeEquipmentTechniqueOutcomeContext context,
        NativeCatalogSnapshot? effectCatalog = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(context);
        NativeEquipmentTechniqueOutcomeCandidate Fail(string status) => new(status);
        bool suppression = plan.Use?.TraitId == "trait.equipment.suppressive-shot";
        if (!context.ExactCommittedPlanAndAttackVerified ||
            (!context.Hit && !(suppression && context.OrdinaryMissVerified)) ||
            (context.OrdinaryMissVerified && (context.Hit || context.DamagingHit)) ||
            !ValidId(context.ActorId) || !ValidId(context.TurnRefreshId) ||
            !ValidId(context.EventId) || !ValidId(context.AttackEventId) ||
            !ValidId(context.TargetId) || context.OperationId == Guid.Empty ||
            plan.Status != "staged" || plan.Use is not { } activation ||
            activation.ActorId != context.ActorId || activation.TurnRefreshId != context.TurnRefreshId ||
            !activation.OncePerRefresh || activation.ParentActivationOperationId is not null ||
            plan.Source is not { } source || source.ProfileId != activation.ProfileId ||
            !ValidId(source.ProfileId) || context.CommittedUses?.Contains(activation) != true ||
            plan.Steps is not { } steps ||
            context.StepIndex < 0 || context.StepIndex >= steps.Count ||
            steps[context.StepIndex].Kind != NativeEquipmentTechniqueStepKind.Attack ||
            steps[context.StepIndex].ProfileId != source.ProfileId ||
            steps[context.StepIndex].TargetId != context.TargetId)
            return Fail("unverified-technique-outcome");
        var effect = activation.TraitId switch
        {
            "trait.equipment.suppressive-shot" when context.StepIndex == 0 &&
                context.TargetAwareOfAttackVerified && ValidId(context.VerifiedTargetFootprintId) &&
                plan.OrdinaryAttackCommitment is { Verified: true } paid &&
                paid.OpportunityIds.Count == 1
                => NativeEquipmentTechniqueOutcomeEffect.NextAttackDisadvantageUntilVoluntaryDeparture,
            "trait.equipment.battery-strike" when context.StepIndex == 1 && context.FirstBatteryHitVerified
                => NativeEquipmentTechniqueOutcomeEffect.PushContest,
            "trait.equipment.hamstring" when context.DamagingHit
                => NativeEquipmentTechniqueOutcomeEffect.HalfSpeed,
            "trait.equipment.reeling-blow" when context.DamagingHit
                => NativeEquipmentTechniqueOutcomeEffect.PreventReactions,
            "trait.equipment.shield-slam" when context.DamagingHit
                => NativeEquipmentTechniqueOutcomeEffect.PushAndProneContest,
            "trait.equipment.skewer" when context.DamagingHit
                => NativeEquipmentTechniqueOutcomeEffect.WeaponGrappleContest,
            _ => (NativeEquipmentTechniqueOutcomeEffect?)null
        };
        if (effect is null) return Fail("mastery-technique-outcome-inapplicable");
        int? displacement = null;
        if (effect is NativeEquipmentTechniqueOutcomeEffect.PushContest or NativeEquipmentTechniqueOutcomeEffect.PushAndProneContest)
        {
            displacement = NativeTraitSpatialEffects.Feet(effectCatalog, activation.TraitId,
                effect == NativeEquipmentTechniqueOutcomeEffect.PushContest ? "push" : "push-and-prone");
            if (displacement is null) return Fail("mastery-effect-unresolved");
        }
        var use = new NativeEquipmentMasteryUse(context.OperationId, context.ActorId,
            context.TurnRefreshId, activation.TraitId, context.EventId, activation.HoldingId,
            activation.HoldingRevision, context.AttackEventId, ProfileId: source.ProfileId,
            ParentActivationOperationId: activation.OperationId, ConstituentStepIndex: context.StepIndex);
        var usage = NativeEquipmentMasteryUsage.Check(use, context.CommittedUses);
        if (usage != "available") return Fail(usage);
        return new("staged", use, effect, context.TargetId,
            displacement,
            effect is NativeEquipmentTechniqueOutcomeEffect.HalfSpeed or
                NativeEquipmentTechniqueOutcomeEffect.PreventReactions or
                NativeEquipmentTechniqueOutcomeEffect.NextAttackDisadvantageUntilVoluntaryDeparture
                ? NativeEquipmentMasteryDeadline.WielderNextStart : NativeEquipmentMasteryDeadline.None,
            suppression ? context.VerifiedTargetFootprintId : null);
    }
}
