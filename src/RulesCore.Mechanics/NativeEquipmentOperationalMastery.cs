namespace RulesCore.Mechanics;

internal enum NativeEquipmentOperationalWindow : byte
{
    Draw, AttackConfigurationTransition, BeforeRangedAttackRoll, MovementEntry,
    MovementEntryAttackSettled, Jump, SunderBeforeDamage
}

internal enum NativeEquipmentOperationalEffect : byte
{
    FreeDraw, IntegratedConfigurationChange, RemoveCloseRangePenalty,
    MovementEntryReactionAttack, MovementStopContest, JumpDistanceExtension,
    AdditionalObjectDamageDie
}

// All facts originate from trusted state owners. The equipment adapter does
// not generate movement, attack, object, or action authorization.
internal sealed record NativeEquipmentOperationalContext(
    string ActorId, string TurnRefreshId, Guid OperationId, string EventId,
    NativeEquipmentOperationalWindow Window, bool SourceAndEventVerified,
    IReadOnlyList<NativeEquipmentMasteryUse>? CommittedUses,
    string? AttackEventId = null, string? TargetId = null,
    bool AccessibleDrawAndOrdinaryTimingVerified = false,
    NativeStandardEquipmentAttackRequest? PriorConfiguration = null,
    bool InteractionCostTransitionVerified = false,
    bool CloseRangePenaltyAppliesVerified = false,
    bool ActualMovementEntryVerified = false,
    bool AuthorizedEntryReactionHitVerified = false,
    bool BraceAndAdjacentBracedAllyVerified = false,
    bool OrdinaryJumpPrerequisitesVerified = false,
    bool EligibleSunderVerified = false, string? ObjectOccurrenceId = null,
    long? ExpectedObjectRevision = null);

internal sealed record NativeEquipmentOperationalCandidate(
    string Status, NativeEquipmentOperationalEffect? Effect = null,
    NativeEquipmentMasteryUse? Use = null, string? HoldingId = null,
    long? HoldingRevision = null, string? TargetId = null,
    string? AttackEventId = null, string? RequiredActivity = null,
    int? Amount = null, int? DieSides = null, string? ObjectOccurrenceId = null,
    long? ExpectedObjectRevision = null, string? ProfileId = null,
    NativeStandardEquipmentAttackRequest? BeforeConfiguration = null,
    NativeStandardEquipmentAttackRequest? AfterConfiguration = null,
    NativeCombatPayment? Payment = null);

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentOperationalCandidate StageOperationalMastery(
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeStandardEquipmentAttackRequest source, string traitId,
        NativeEquipmentOperationalContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(source);
        NativeEquipmentOperationalCandidate Fail(string status) => new(status);
        if (!context.SourceAndEventVerified || !ValidId(context.ActorId) ||
            !ValidId(context.TurnRefreshId) || !ValidId(context.EventId) ||
            context.OperationId == Guid.Empty || !Enum.IsDefined(context.Window) ||
            !ValidId(traitId) || !catalog.TryGetById(traitId, out var trait) ||
            trait?.Category != "trait" || Text(trait.Definition, "traitCategory") != "equipment-mastery" ||
            CategoryOf(source.EquipmentTypeId) != "weapon")
            return Fail("invalid-operational-mastery-context");

        // Quick Draw and Pole Vaulter depend on handling, not on the ability
        // to execute an outgoing attack (e.g. drawing a weighted net).
        bool handlingOnly = traitId is "trait.equipment.quick-draw" or "trait.equipment.pole-vaulter";
        NativeEquipmentTrainingProfile? training;
        NativeStandardEquipmentAttackResult? profile = null;
        if (handlingOnly)
        {
            var handled = ResolveVerifiedItemHandling(projection, item, source);
            if (handled.Status != "resolved") return Fail(handled.Status);
            training = handled.Training;
        }
        else
        {
            var resolved = ResolveVerifiedItemAttackProfile(projection, item, source with { DistanceFeet = null });
            if (resolved.Status != "resolved" || resolved.Profile is not { } selected)
                return Fail(resolved.Status);
            profile = selected;
            training = profile.Training;
        }
        if (training?.Traits.Traits.Any(t => t.TraitId == traitId && t.Status == "available") != true)
            return Fail("mastery-trait-unavailable");

        bool attack = ValidId(context.AttackEventId);
        bool otherTarget = ValidId(context.TargetId) && context.TargetId != context.ActorId;
        bool melee = profile?.Delivery == "melee";
        NativeEquipmentOperationalCandidate Stage(NativeEquipmentOperationalEffect effect,
            string? target = null, string? activity = null, int? amount = null, int? sides = null,
            bool activated = false, bool once = false, bool objectDamage = false,
            bool transition = false, NativeCombatPayment? payment = null)
        {
            NativeEquipmentMasteryUse? use = null;
            if (activated)
            {
                use = new(context.OperationId, context.ActorId, context.TurnRefreshId, traitId,
                    context.EventId, item.HoldingId, item.Revision, context.AttackEventId,
                    OncePerRefresh: once);
                var usage = NativeEquipmentMasteryUsage.Check(use, context.CommittedUses);
                if (usage != "available") return Fail(usage);
            }
            return new("staged", effect, use, item.HoldingId, item.Revision, target,
                context.AttackEventId, activity, amount, sides,
                objectDamage ? context.ObjectOccurrenceId : null,
                objectDamage ? context.ExpectedObjectRevision : null, profile?.ProfileId,
                transition ? context.PriorConfiguration : null, transition ? source : null, payment);
        }

        switch (traitId)
        {
            case "trait.equipment.quick-draw" when context.Window == NativeEquipmentOperationalWindow.Draw &&
                context.AccessibleDrawAndOrdinaryTimingVerified:
                // An accessible ordinary draw is nominally an Object Interaction.
                // Preserve the mastery even if that turn's interaction was spent.
                var payment = NativeActivityCostTraits.Resolve(catalog, traitId, NativeActivityCostTraits.Draw,
                    NativeCombatPayment.ObjectInteraction);
                if (payment is null)
                    return Fail("invalid-operational-mastery-cost");
                return Stage(NativeEquipmentOperationalEffect.FreeDraw, activated: true, once: true, payment: payment);
            case "trait.equipment.flexible-weaponry" when context.Window ==
                NativeEquipmentOperationalWindow.AttackConfigurationTransition &&
                attack && context.InteractionCostTransitionVerified && context.PriorConfiguration is { } prior &&
                prior.EquipmentTypeId == source.EquipmentTypeId &&
                (prior.ProfileId != source.ProfileId || prior.HandsUsed != source.HandsUsed ||
                    prior.OperatingMode != source.OperatingMode):
                var before = ResolveVerifiedItemHandling(projection, item, prior);
                if (before.Status != "resolved") return Fail(before.Status);
                return Stage(NativeEquipmentOperationalEffect.IntegratedConfigurationChange,
                    activated: true, once: true, transition: true);
            case "trait.equipment.close-quarters-combat" when context.Window ==
                NativeEquipmentOperationalWindow.BeforeRangedAttackRoll &&
                attack && otherTarget && (profile?.Delivery is "projectile" or "thrown") &&
                context.CloseRangePenaltyAppliesVerified:
                return Stage(NativeEquipmentOperationalEffect.RemoveCloseRangePenalty, context.TargetId);
            case "trait.equipment.constant-vigilance" when context.Window ==
                NativeEquipmentOperationalWindow.MovementEntry && melee && otherTarget &&
                context.ActualMovementEntryVerified:
                return Stage(NativeEquipmentOperationalEffect.MovementEntryReactionAttack, context.TargetId,
                    activity: "reaction", activated: true);
            case "trait.equipment.pike-wall" when context.Window ==
                NativeEquipmentOperationalWindow.MovementEntryAttackSettled && melee && attack && otherTarget &&
                context.ActualMovementEntryVerified && context.AuthorizedEntryReactionHitVerified &&
                context.BraceAndAdjacentBracedAllyVerified:
                return Stage(NativeEquipmentOperationalEffect.MovementStopContest, context.TargetId,
                    activated: true);
            case "trait.equipment.pole-vaulter" when context.Window == NativeEquipmentOperationalWindow.Jump &&
                context.OrdinaryJumpPrerequisitesVerified:
                return Stage(NativeEquipmentOperationalEffect.JumpDistanceExtension, amount: 5);
            case "trait.equipment.shattered-steel" when context.Window ==
                NativeEquipmentOperationalWindow.SunderBeforeDamage && attack &&
                context.EligibleSunderVerified && ValidId(context.ObjectOccurrenceId) &&
                context.ExpectedObjectRevision is >= 0 && profile?.Dice is { } dice &&
                profile.DamageType is not null:
                return Stage(NativeEquipmentOperationalEffect.AdditionalObjectDamageDie,
                    amount: 1, sides: dice.Sides, objectDamage: true);
            default:
                return Fail("mastery-operational-trigger-inapplicable");
        }
    }
}
