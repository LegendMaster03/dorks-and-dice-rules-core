using RulesCore.Content;

namespace RulesCore.Mechanics;

// Trusted receiver for a paid technique's ordinary melee attack. The
// authority retains the declaration, child receipts and verified damage
// composition. This is not a public grant or a second Attack Action.
internal sealed record NativeTechniqueAbilityDamage(int DamageBeforeAbility, int AppliedAbilityModifier,
    string? CriticalAbilityGroupId = null, int? CriticalStaticBeforeAbility = null);
// The original damage has already been committed by its actual health owner.
// Retain the receipt and ordinary HP outcome; never replay that settlement.
internal sealed record NativeTechniqueOriginatingHit(NativeVerifiedDamageRequest Damage,
    NativeCombatHealthSettlementPlan Settlement);
internal sealed record NativeEquipmentTechniqueAttackRequest(
    NativeEquipmentTechniqueCommitmentPlan Commitment, NativeEquipmentTechniqueChild Child,
    IReadOnlyList<string> SettledChildEventIds, IReadOnlyList<NativeEquipmentMasteryUse> CommittedUses,
    long ExpectedActivityRevision, NativeStandardEquipmentAttackRequest Source,
    NativeVerifiedCombatAttackRequest Attack, NativeCombatEventCommand Resolution,
    NativeCombatHealthSettlementRequest? Damage = null, NativeTechniqueAbilityDamage? AbilityDamage = null,
    NativeTechniqueOriginatingHit? OriginatingHit = null, NativeEquipmentPrecisionEvidence? Precision = null,
    NativeEquipmentTechniquePrecisionRollPlan? PrecisionRoll = null, NativeEquipmentTechniquePrefix? Prefix = null);
internal interface INativeEquipmentTechniqueAttackAuthority : INativeCombatHealthSettlementAuthority,
    INativeCombatActivityAuthority, INativeCombatEventAuthority
{
    // Verify actual paid declaration and complete ordered terminal child
    // history, exact unconsumed child, current holding/profile/target and
    // geometry, training, actual retained precision roll and grant, damage components and all dependencies.
    // Suppress optional attack riders and recursive advanced techniques on
    // this child, including effects supplied through other adapters.
    // For Cleave verify the actual originating committed damage receipt, its
    // same eligible physical source, target adjacency and non-recursive use.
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
            r.Child, r.SettledChildEventIds, r.CommittedUses, r.ExpectedActivityRevision, r.Source, r.Resolution,
            precision: r.Precision, precisionAuthority: authority as INativeEquipmentPrecisionAuthority, prefix: r.Prefix);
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
        if (!MatchesTechniquePrecisionRoll(activity, events, child, r.Precision, r.PrecisionRoll, attack))
            return Fail("invalid-input", "Selected constituent requires its exact historically received precision roll.");
        bool heavy = child.TraitId == "trait.equipment.heavy-cleave";
        bool cleave = child.TraitId == "trait.equipment.cleave";
        if (child.Step.Kind != (heavy ? NativeEquipmentTechniqueStepKind.ExcessDamageTransferAttack :
                NativeEquipmentTechniqueStepKind.Attack) || child.Step.SharesPriorProjectile ||
            (heavy ? child.Step.IncomingDamageCap is not > 0 || child.Step.OmitPositiveAbilityDamage :
                child.Step.IncomingDamageCap is not null))
            return Fail("adjudication-required", "Use the applicable specialized constituent receiver.");
        if (heavy || cleave)
        {
            if (r.OriginatingHit is not { Damage: { Origin: NativeDamageOriginKind.Attack, Attack: { } original } origin,
                    Settlement: { Status: "resolved", Damage: { Status: "resolved", Attack: { Attack: { Hit: true } },
                        Health: { State: { } } prior }, Health: { } } } hitEvidence ||
                origin.AttackDisposition is not (NativeDamageAttackDisposition.OrdinaryHit or NativeDamageAttackDisposition.ResolvedCriticalHit) ||
                origin.EncounterId != activity.EncounterId || original.EncounterId != activity.EncounterId ||
                original.EventId != r.Commitment.Technique!.Use!.OriginatingAttackId ||
                original.EventId == child.ChildEventId || original.AttackerId != child.ActorId ||
                original.DefenderId != origin.TargetId || origin.TargetId == child.Step.TargetId ||
                original.AttackKind != "melee" || original.Training?.Kind != NativeCombatAttackSourceKind.Weapon ||
                origin.SourceId != original.SourceId || origin.RulesetId != catalog.RulesetId ||
                origin.Fingerprint != catalog.Fingerprint || !ValidId(origin.EventId) ||
                origin.EventId == original.EventId || origin.EventId == child.ChildEventId ||
                origin.EventId == child.DeclarationEventId || origin.EventId == checkpoint.CommandId ||
                (heavy && (!prior.ReachedZero || prior.State!.CurrentHitPoints != 0 ||
                    prior.ExcessDamage <= 0 || prior.ExcessDamage != child.Step.IncomingDamageCap ||
                    hitEvidence.Settlement.Health!.CurrentHitPoints != 0)) ||
                (cleave && !child.Step.OmitPositiveAbilityDamage))
                return Fail("invalid-input", "Exact originating committed hit and applicable ordinary HP excess required.");
        }
        else if (r.OriginatingHit is not null)
            return Fail("invalid-input", "Originating damage evidence is specific to Cleave riders.");
        if (profile.Delivery != "melee" || profile.EffectTraitId is not null || profile.Ammunition is not null ||
            profile.DamageType is null || attack.AttackKind != "melee" ||
            (profile.Defense == "normal" ? attack.DefenseProfile != NativeDefenseProfile.Normal :
                profile.Defense != "touch" || attack.DefenseProfile != NativeDefenseProfile.Touch))
            return Fail("adjudication-required", "This receiver is limited to ordinary damaging melee profiles and their authored defense.");
        var qualification = AttackQualification(profile);
        if (qualification == NativeCombatWeaponQualification.Unknown || attack.Training.WeaponQualification != qualification)
            return Fail("qualification-required", "Use the verified selected weapon or shield's training.");
        if (CategoryOf(r.Source.EquipmentTypeId) == "shield" &&
            (profile.ProfileId != "bash" || profile.GoverningAbility != "strength" ||
                profile.DamageType != "bludgeoning" || profile.Defense != "normal" ||
                profile.Training?.Coverage.TrainingLevel is not >= 1 ||
                attack.Training.WeaponQualification != NativeCombatWeaponQualification.Proficient))
            return Fail("qualification-required", "Shield technique requires the verified trained bash profile.");
        if (magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current magical catalog required.");
        if (!authority.Authorizes(catalog, activity, events, projection, item, health, magic, r))
            return Fail("unauthorized", "Exact unconsumed constituent and complete current consequences not verified.");

        var rolled = NativeVerifiedCombatAttack.Resolve(catalog, attack, authority);
        if (rolled.Status is not ("resolved" or "critical-resolution-required") ||
            rolled.Attack?.Hit is not bool hit)
            return Fail(rolled.Status, rolled.Reason ?? "Attack unresolved.");
        NativeCombatHealthSettlementPlan? damage = null;
        if (heavy && rolled.Status != "resolved")
            return Fail("critical-resolution-required", "Heavy Cleave never escalates transferred damage; exceptional roll settlement remains separate.");
        if (hit)
        {
            if (r.Damage is not { Damage: { } d })
                return Fail("damage-required", "Receive the exact verified hit damage.");
            if (d.Origin != NativeDamageOriginKind.Attack || d.Attack != attack ||
                d.EventId == child.DeclarationEventId || d.EventId == checkpoint.CommandId ||
                children.Any(x => x.ChildEventId == d.EventId) ||
                r.OriginatingHit is { Damage: { } originalDamage } &&
                    (d.EventId == originalDamage.EventId || d.EventId == originalDamage.Attack!.EventId))
                return Fail("invalid-input", "Damage must refer to the exact attack with a distinct receipt.");
            if (heavy && (d.IncomingDamage != child.Step.IncomingDamageCap ||
                d.AttackDisposition != NativeDamageAttackDisposition.OrdinaryHit || d.CriticalEvidenceId is not null))
                return Fail("invalid-input", "Transfer only the verified excess, before the recipient's ordinary mitigation.");
            if (child.Step.OmitPositiveAbilityDamage)
            {
                var omitted = ValidateOmittedAbilityDamage(rolled, attack, d, r.AbilityDamage, profile.DamageType);
                if (omitted is not null)
                    return Fail(omitted, "Retain any negative governing ability contribution but omit its positive damage in the exact typed composition.");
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

    // Shared with the released projectile constituent. The owner verifies
    // the source of each static contribution; the typed critical group's
    // actual static subtotal must include the permitted ability term once.
    // Ordinary damage retains the established scalar receiving contract.
    private static string? ValidateOmittedAbilityDamage(NativeVerifiedCombatAttackResult rolled,
        NativeVerifiedCombatAttackRequest attack, NativeVerifiedDamageRequest damage,
        NativeTechniqueAbilityDamage? ability, string? damageType)
    {
        if (rolled.Status == "critical-resolution-required" &&
            (damage.TypedCritical is null || damage.DamageGroups is null || damage.CriticalChain is null))
            return "adjudication-required";
        if (ability is null || ability.DamageBeforeAbility < 0 ||
            ability.AppliedAbilityModifier != Math.Min(0, attack.Training.AbilityModifier) ||
            (long)ability.DamageBeforeAbility + ability.AppliedAbilityModifier != damage.IncomingDamage)
            return "invalid-input";
        if (rolled.Status == "resolved")
            return ability.CriticalAbilityGroupId is null && ability.CriticalStaticBeforeAbility is null
                ? null : "invalid-input";
        if (rolled.Status != "critical-resolution-required" ||
            damage.AttackDisposition != NativeDamageAttackDisposition.ResolvedCriticalHit ||
            damageType is null || ability.CriticalAbilityGroupId != damageType ||
            ability.CriticalStaticBeforeAbility is not int beforeStatic ||
            damage.TypedCritical?.Groups is not { } groups || groups.Any(g => g is null))
            return "invalid-input";
        var matched = groups.Where(g => g.DamageTypeId == damageType).Take(2).ToArray();
        return matched.Length == 1 &&
            (long)beforeStatic + ability.AppliedAbilityModifier == matched[0].StaticModifier
            ? null : "invalid-input";
    }

}
