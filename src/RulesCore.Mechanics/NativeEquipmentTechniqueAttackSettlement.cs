using RulesCore.Content;

namespace RulesCore.Mechanics;

// Trusted receiver for a paid technique's ordinary melee attack. The
// authority retains the declaration, child receipts and verified damage
// composition. This is not a public grant or a second Attack Action.
internal sealed record NativeTechniqueAbilityDamage(int DamageBeforeAbility, int AppliedAbilityModifier);
internal sealed record NativeEquipmentTechniqueAttackRequest(
    NativeEquipmentTechniqueCommitmentPlan Commitment, NativeEquipmentTechniqueChild Child,
    IReadOnlyList<string> SettledChildEventIds, IReadOnlyList<NativeEquipmentMasteryUse> CommittedUses,
    long ExpectedActivityRevision, NativeStandardEquipmentAttackRequest Source,
    NativeVerifiedCombatAttackRequest Attack, NativeCombatEventCommand Resolution,
    NativeCombatHealthSettlementRequest? Damage = null, NativeTechniqueAbilityDamage? AbilityDamage = null);
internal interface INativeEquipmentTechniqueAttackAuthority : INativeCombatHealthSettlementAuthority,
    INativeCombatActivityAuthority, INativeCombatEventAuthority
{
    // Verify actual paid declaration and complete ordered terminal child
    // history, exact unconsumed child, current holding/profile/target and
    // geometry, training, rolls, damage components and all dependencies.
    // Suppress optional attack riders and recursive advanced techniques on
    // this child, including effects supplied through other adapters.
    // Persist child consumption, activity, event and consequences together.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState activity,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeEquipmentTechniqueAttackRequest request);
}
internal sealed record NativeEquipmentTechniqueAttackPlan(string Status,
    NativeCombatActivityState? Activity = null, NativeCombatEventState? Events = null,
    NativeVerifiedCombatAttackResult? Attack = null, NativeCombatHealthSettlementPlan? Damage = null,
    NativeEquipmentTechniqueChild? ConsumedChild = null, string? Reason = null);

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentTechniqueAttackPlan PlanTechniqueAttack(
        NativeCombatActivityState activity, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeEquipmentTechniqueAttackRequest request, INativeEquipmentTechniqueAttackAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(magic);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        NativeEquipmentTechniqueAttackPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        var validation = ValidateTechniqueChild(activity, events, projection, item, r.Commitment,
            r.Child, r.SettledChildEventIds, r.CommittedUses, r.ExpectedActivityRevision, r.Source, r.Resolution);
        if (validation.Status != "resolved" || validation.Profile is not { } profile)
            return Fail(validation.Status, validation.Reason ?? "Constituent validation rejected.");
        var child = r.Child;
        var checkpoint = r.Resolution;
        var children = r.Commitment.Children!;
        if (!NativeHealthResolution.Valid(health) || !NativeMagicalPersistence.Valid(magic) ||
            r.Attack is not { } attack || attack.EncounterId != events.EncounterId ||
            attack.EventId != child.ChildEventId || attack.AttackerId != child.ActorId ||
            attack.DefenderId != child.Step.TargetId || attack.SourceId != child.TraitId ||
            attack.Training is not { Kind: NativeCombatAttackSourceKind.Weapon } ||
            attack.OffensiveGrant is not null || attack.AttackerPosture != activity.DefensePosture)
            return Fail("invalid-input", "Exact constituent attack and current health and magic required.");
        if (child.Step.Kind != NativeEquipmentTechniqueStepKind.Attack ||
            child.Step.SharesPriorProjectile || child.Step.IncomingDamageCap is not null)
            return Fail("adjudication-required", "Use the specialized contest, projectile or excess-damage receiver.");
        if (profile.Delivery != "melee" || profile.EffectTraitId is not null || profile.Ammunition is not null ||
            profile.DamageType is null || attack.AttackKind != "melee" ||
            (profile.Defense == "normal" ? attack.DefenseProfile != NativeDefenseProfile.Normal :
                profile.Defense != "touch" || attack.DefenseProfile != NativeDefenseProfile.Touch))
            return Fail("adjudication-required", "This receiver is limited to ordinary damaging melee profiles and their authored defense.");
        if (magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current magical catalog required.");
        if (!authority.Authorizes(catalog, activity, events, projection, item, health, magic, r))
            return Fail("unauthorized", "Exact unconsumed constituent and complete current consequences not verified.");

        var rolled = NativeVerifiedCombatAttack.Resolve(catalog, attack, authority);
        if (rolled.Status is not ("resolved" or "critical-resolution-required") ||
            rolled.Attack?.Hit is not bool hit)
            return Fail(rolled.Status, rolled.Reason ?? "Attack unresolved.");
        NativeCombatHealthSettlementPlan? damage = null;
        if (hit)
        {
            if (r.Damage is not { Damage: { } d })
                return Fail("damage-required", "Receive the exact verified hit damage.");
            if (d.Origin != NativeDamageOriginKind.Attack || d.Attack != attack ||
                d.EventId == child.DeclarationEventId || d.EventId == checkpoint.CommandId ||
                children.Any(x => x.ChildEventId == d.EventId))
                return Fail("invalid-input", "Damage must refer to the exact attack with a distinct receipt.");
            if (child.Step.OmitPositiveAbilityDamage)
            {
                if (rolled.Status != "resolved")
                    return Fail("adjudication-required", "Critical damage with an omitted ability contribution requires verified composition.");
                if (r.AbilityDamage is not { } ability || ability.DamageBeforeAbility < 0 ||
                    ability.AppliedAbilityModifier != Math.Min(0, attack.Training.AbilityModifier) ||
                    (long)ability.DamageBeforeAbility + ability.AppliedAbilityModifier != d.IncomingDamage)
                    return Fail("invalid-input", "Retain any negative governing ability contribution but omit its positive damage.");
            }
            else if (r.AbilityDamage is not null)
                return Fail("invalid-input", "No omission-specific composition on this child.");
            damage = NativeCombatHealthSettlement.PlanDamage(catalog, health, magic, r.Damage, authority);
            if (damage.Status != "resolved" || damage.Health is null || damage.Magic is null)
                return Fail(damage.Status, damage.Reason ?? "Hit consequences unresolved.");
        }
        else
        {
            if (rolled.Status != "resolved")
                return Fail("critical-resolution-required", "Critical failure consequences require separate settlement.");
            if (r.Damage is not null || r.AbilityDamage is not null)
                return Fail("invalid-input", "Ordinary miss does not authorize hit damage.");
        }
        // Mark the actual individual attempt without charging an Action,
        // Bonus Action or another attack slot: the parent already paid.
        var committed = NativeCombatCommitmentResolution.Plan(activity, events,
            new(child.ChildEventId, activity.Revision, activity.EncounterId, child.ActorId,
                activity.TurnId, child.TraitId, NativeCombatActivityKind.IndividualAttack),
            checkpoint, authority, authority);
        if (committed.Status != "resolved" || committed.Activity is null || committed.Events is null)
            return Fail(committed.Status, committed.Reason ?? "Constituent completion rejected.");
        return new("resolved", committed.Activity, committed.Events, rolled, damage, child);
    }
}
