namespace RulesCore.Mechanics;

internal enum NativeEquipmentDefenseWindow : byte
{
    IncomingAttackBeforeOutcome, PhysicalWeaponHitBeforeDamage, OwnBlockSettled
}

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
    bool AttackerWithinRepositionReachVerified = false);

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
        NativeEquipmentDefenseContext context)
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
            !ValidId(traitId) || !catalog.TryGetById(traitId, out var trait) ||
            trait?.Category != "trait" || Text(trait.Definition, "traitCategory") != "equipment-mastery")
            return Fail("invalid-defense-context");

        // Incoming attack distance is not the defender's attack distance.
        // Resolve the actual held item's melee/bash configuration without
        // imposing an outgoing attack range check or paying an attack slot.
        var shield = CategoryOf(source.EquipmentTypeId) == "shield";
        var resolved = ResolveVerifiedItemAttackProfile(projection, item,
            source with { DistanceFeet = null, ProfileId = shield ? "bash" : source.ProfileId });
        if (resolved.Status != "resolved" || resolved.Profile is not { } profile)
            return Fail(resolved.Status);
        bool Available(string id) => profile.Training?.Traits.Traits.Any(t =>
            t.TraitId == id && t.Status == "available") == true;
        if (!Available(traitId)) return Fail("mastery-trait-unavailable");

        bool self = context.ActorId == context.ProtectedTargetId;
        bool beforeOutcome = context.Window == NativeEquipmentDefenseWindow.IncomingAttackBeforeOutcome;
        bool beforeDamage = context.Window == NativeEquipmentDefenseWindow.PhysicalWeaponHitBeforeDamage;
        bool shieldHit = shield && beforeDamage && context.PhysicalWeaponAttack &&
            context.ShieldAcBonus is >= 0 and <= 1_000_000;
        bool meleeSource = !shield && profile.Delivery == "melee";
        NativeEquipmentDefenseCandidate Stage(NativeEquipmentDefenseEffect effect, string target,
            int amount, int? die = null, bool reaction = false, bool activated = false)
        {
            NativeEquipmentMasteryUse? use = null;
            if (activated)
            {
                use = new(context.OperationId, context.ActorId, context.TurnRefreshId, traitId,
                    context.EventId, item.HoldingId, item.Revision, context.AttackEventId);
                var usage = NativeEquipmentMasteryUsage.Check(use, context.CommittedUses);
                if (usage != "available") return Fail(usage);
            }
            return new("staged", effect, target, amount, die, reaction ? "reaction" : null,
                use, context.AttackEventId, item.HoldingId, item.Revision);
        }

        switch (traitId)
        {
            case "trait.equipment.quick-parry" when meleeSource && self && beforeOutcome &&
                context.MeleeWeaponAttack && Available("trait.equipment.parry"):
                return Stage(NativeEquipmentDefenseEffect.ReactionArmorClass, context.ActorId, 4,
                    reaction: true, activated: true);
            case "trait.equipment.bulwark" when shieldHit && self:
                return Stage(NativeEquipmentDefenseEffect.ReactionFlatReduction, context.ActorId,
                    context.ShieldAcBonus!.Value, 10, reaction: true, activated: true);
            case "trait.equipment.interception" when shieldHit && !self &&
                context.AdjacentAllyInterpositionVerified:
                // Bulwark changes the same Block die, not a second response.
                return Stage(NativeEquipmentDefenseEffect.ReactionFlatReduction, context.ProtectedTargetId,
                    context.ShieldAcBonus!.Value,
                    Available("trait.equipment.bulwark") ? 10 : 6, reaction: true, activated: true);
            case "trait.equipment.shield-wall" when shield && self && beforeOutcome &&
                context.MatchingWillingShieldWallAllyVerified:
                return Stage(NativeEquipmentDefenseEffect.ShieldArmorClass, context.ActorId, 1);
            case "trait.equipment.nimble-duelist" when meleeSource && self && beforeOutcome &&
                profile.Handling?.Handling == NativeEquipmentHandlingCategory.Light &&
                context.PartialDefenseWithoutShieldVerified:
                return Stage(NativeEquipmentDefenseEffect.DodgeArmorClass, context.ActorId, 1);
            case "trait.equipment.fortified-position" when meleeSource && self && beforeOutcome &&
                context.BraceVerified && context.MeleeWeaponAttack:
                return Stage(NativeEquipmentDefenseEffect.BraceArmorClass, context.ActorId, 2);
            case "trait.equipment.redirect-strike" when shield && self &&
                context.Window == NativeEquipmentDefenseWindow.OwnBlockSettled &&
                context.MeleeWeaponAttack && context.PhysicalWeaponAttack &&
                context.OwnBlockReducedMeleeDamageToZeroVerified &&
                context.AttackerWithinRepositionReachVerified:
                return Stage(NativeEquipmentDefenseEffect.RepositionContest, context.AttackerId, 5,
                    activated: true);
            default:
                return Fail("mastery-defense-trigger-inapplicable");
        }
    }
}
