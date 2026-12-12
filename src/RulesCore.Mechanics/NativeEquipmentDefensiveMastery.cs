namespace RulesCore.Mechanics;

internal enum NativeEquipmentDefenseWindow : byte
{
    IncomingAttackBeforeOutcome, PhysicalWeaponHitBeforeDamage, OwnBlockSettled
}

internal enum NativeEquipmentOrdinaryDefense : byte { Parry, Block }

internal enum NativeEquipmentDefenseEffect : byte
{
    ReactionArmorClass, ReactionFlatReduction, ShieldArmorClass, DodgeArmorClass,
    BraceArmorClass, RepositionContest
}

// The encounter owner verifies the exact incoming attack, timing, source
// grip/holding, posture, applicable defense and geometry. These flags are
// internal facts, not caller assertions. ShieldAcBonus is the verified actual
// shield contribution for Block, not a total AC or an unverified base value.
internal sealed record NativeEquipmentDefenseContext(
    string ActorId, string TurnRefreshId, Guid OperationId, string EventId,
    string AttackEventId, string AttackerId, string ProtectedTargetId,
    NativeEquipmentDefenseWindow Window, bool SourceAndEventVerified,
    bool MeleeWeaponAttack, bool PhysicalWeaponAttack,
    IReadOnlyList<NativeEquipmentMasteryUse>? CommittedUses,
    int? ShieldAcBonus = null, bool AdjacentAllyInterpositionVerified = false,
    bool MatchingWillingShieldWallAllyVerified = false,
    bool PartialDefenseWithoutShieldVerified = false, bool BraceVerified = false,
    bool OwnBlockReducedMeleeDamageToZeroVerified = false,
    bool AttackerWithinRepositionReachVerified = false, bool MeleeAttackVerified = false);

internal sealed record NativeEquipmentDefenseCandidate(
    string Status, NativeEquipmentDefenseEffect? Effect = null,
    string? TargetId = null, int? Amount = null, int? DieSides = null,
    string? RequiredActivity = null, NativeEquipmentMasteryUse? Use = null,
    string? AttackEventId = null, string? HoldingId = null, long? HoldingRevision = null);

public sealed partial class NativeEquipmentQualifications
{
    // Stages only source-specific entitlement and magnitude. The shared
    // defensive response owns Reaction payment, interruption, verified dice,
    // and attack/grouped-damage grants. Passive bonuses go to the existing
    // defense profile owner, not the paid response planner.
    internal NativeEquipmentDefenseCandidate StageDefensiveMastery(
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeStandardEquipmentAttackRequest source, string traitId,
        NativeEquipmentDefenseContext context) =>
        StageEquipmentDefense(projection, item, source, traitId, context, ordinary: false);

    // Ordinary Parry/Block are source-specific entitlements, not universal
    // reactions. An unlocked improvement applies to the same paid response.
    internal NativeEquipmentDefenseCandidate StageOrdinaryEquipmentDefense(
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeStandardEquipmentAttackRequest source, NativeEquipmentOrdinaryDefense defense,
        NativeEquipmentDefenseContext context)
    {
        if (!Enum.IsDefined(defense)) return new("invalid-defense-context");
        return StageEquipmentDefense(projection, item, source,
            defense == NativeEquipmentOrdinaryDefense.Parry ? "trait.equipment.parry" : "ordinary-block",
            context, ordinary: true);
    }

    private NativeEquipmentDefenseCandidate StageEquipmentDefense(
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeStandardEquipmentAttackRequest source, string traitId,
        NativeEquipmentDefenseContext context, bool ordinary)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(source);
        NativeEquipmentDefenseCandidate Fail(string status) => new(status);
        if (!context.SourceAndEventVerified || !ValidId(context.ActorId) ||
            !ValidId(context.TurnRefreshId) || !ValidId(context.EventId) ||
            !ValidId(context.AttackEventId) || !ValidId(context.AttackerId) ||
            !ValidId(context.ProtectedTargetId) || context.ActorId == context.AttackerId ||
            context.OperationId == Guid.Empty || !Enum.IsDefined(context.Window) ||
            !ValidId(traitId) || (!ordinary &&
                (!catalog.TryGetById(traitId, out var trait) ||
                trait?.Category != "trait" || Text(trait.Definition, "traitCategory") != "equipment-mastery")))
            return Fail("invalid-defense-context");

        // Resolve actual handling and training without requiring an
        // outgoing target, range, natural reach, ammunition or attack.
        var shield = CategoryOf(source.EquipmentTypeId) == "shield";
        var resolved = ResolveVerifiedItemHandling(projection, item,
            source with { DistanceFeet = null, ProfileId = shield ? null : source.ProfileId });
        if (resolved.Status != "resolved" || resolved.Training is not { } training)
            return Fail(resolved.Status);
        bool Available(string id) => training.Traits.Traits.Any(t =>
            t.TraitId == id && t.Status == "available");
        if (!ordinary && !Available(traitId)) return Fail("mastery-trait-unavailable");
        bool meleeSource = !shield && catalog.TryGetById(source.EquipmentTypeId, out var type) &&
            type is not null && TrySelectedProfile(type.Definition, source.ProfileId, out var selected) &&
            Text(selected, "delivery") == "melee";

        bool self = context.ActorId == context.ProtectedTargetId;
        bool beforeOutcome = context.Window == NativeEquipmentDefenseWindow.IncomingAttackBeforeOutcome;
        bool beforeDamage = context.Window == NativeEquipmentDefenseWindow.PhysicalWeaponHitBeforeDamage;
        bool shieldHit = shield && beforeDamage && context.PhysicalWeaponAttack &&
            context.ShieldAcBonus is >= 0 and <= 1_000_000;
        NativeEquipmentDefenseCandidate Stage(NativeEquipmentDefenseEffect effect, string target,
            int amount, int? die = null, bool reaction = false, bool activated = false,
            string? improvement = null)
        {
            NativeEquipmentMasteryUse? use = null;
            if (activated)
            {
                use = new(context.OperationId, context.ActorId, context.TurnRefreshId, improvement ?? traitId,
                    context.EventId, item.HoldingId, item.Revision, context.AttackEventId);
                var usage = NativeEquipmentMasteryUsage.Check(use, context.CommittedUses);
                if (usage != "available") return Fail(usage);
            }
            return new("staged", effect, target, amount, die, reaction ? "reaction" : null,
                use, context.AttackEventId, item.HoldingId, item.Revision);
        }

        NativeEquipmentDefenseCandidate StageArmorClass(NativeEquipmentDefenseEffect effect,
            string componentId, bool reaction = false, bool activated = false, string? improvement = null) =>
            NativeTraitActivityDefenseEffects.ArmorClass(catalog, componentId) is int amount
                ? Stage(effect, context.ActorId, amount, reaction: reaction, activated: activated, improvement: improvement)
                : Fail("mastery-effect-unresolved");

        NativeEquipmentDefenseCandidate StageBlock(string target, bool improved, bool activated,
            string? improvement = null) =>
            NativeTraitActivityDefenseEffects.BlockDieSides(catalog, improved) is int sides
                ? Stage(NativeEquipmentDefenseEffect.ReactionFlatReduction, target,
                    context.ShieldAcBonus!.Value, sides, reaction: true, activated: activated, improvement: improvement)
                : Fail("mastery-effect-unresolved");

        switch (traitId)
        {
            case "trait.equipment.parry" when ordinary && meleeSource && self && beforeOutcome &&
                context.MeleeWeaponAttack && Available("trait.equipment.parry"):
                bool quick = Available("trait.equipment.quick-parry");
                return StageArmorClass(NativeEquipmentDefenseEffect.ReactionArmorClass,
                    quick ? "trait.equipment.quick-parry" : "trait.equipment.parry",
                    reaction: true, activated: quick, improvement: "trait.equipment.quick-parry");
            case "ordinary-block" when ordinary && shieldHit && self && training.Coverage.Proficient == true:
                bool bulwark = Available("trait.equipment.bulwark");
                return StageBlock(context.ActorId, bulwark, activated: bulwark,
                    improvement: "trait.equipment.bulwark");
            case "trait.equipment.quick-parry" when meleeSource && self && beforeOutcome &&
                context.MeleeWeaponAttack && Available("trait.equipment.parry"):
                return StageArmorClass(NativeEquipmentDefenseEffect.ReactionArmorClass, traitId,
                    reaction: true, activated: true);
            case "trait.equipment.bulwark" when shieldHit && self:
                return StageBlock(context.ActorId, improved: true, activated: true);
            case "trait.equipment.interception" when shieldHit && !self &&
                context.AdjacentAllyInterpositionVerified:
                // Bulwark changes the same Block die, not a second response.
                return StageBlock(context.ProtectedTargetId,
                    Available("trait.equipment.bulwark"), activated: true);
            case "trait.equipment.shield-wall" when shield && self && beforeOutcome &&
                context.MatchingWillingShieldWallAllyVerified:
                return StageArmorClass(NativeEquipmentDefenseEffect.ShieldArmorClass, traitId);
            case "trait.equipment.nimble-duelist" when !shield && self && beforeOutcome &&
                resolved.Handling?.Handling == NativeEquipmentHandlingCategory.Light &&
                context.PartialDefenseWithoutShieldVerified:
                return StageArmorClass(NativeEquipmentDefenseEffect.DodgeArmorClass, traitId);
            case "trait.equipment.fortified-position" when meleeSource && self && beforeOutcome &&
                context.BraceVerified && (context.MeleeAttackVerified || context.MeleeWeaponAttack):
                return StageArmorClass(NativeEquipmentDefenseEffect.BraceArmorClass, traitId);
            case "trait.equipment.redirect-strike" when shield && self &&
                context.Window == NativeEquipmentDefenseWindow.OwnBlockSettled &&
                context.MeleeWeaponAttack && context.PhysicalWeaponAttack &&
                context.OwnBlockReducedMeleeDamageToZeroVerified &&
                context.AttackerWithinRepositionReachVerified:
                return NativeTraitSpatialEffects.Feet(catalog, traitId, "reposition") is int reposition
                    ? Stage(NativeEquipmentDefenseEffect.RepositionContest, context.AttackerId, reposition, activated: true)
                    : Fail("mastery-effect-unresolved");
            default:
                return Fail("mastery-defense-trigger-inapplicable");
        }
    }
}
