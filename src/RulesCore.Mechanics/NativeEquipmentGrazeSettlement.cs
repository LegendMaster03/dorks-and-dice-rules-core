using RulesCore.Content;

namespace RulesCore.Mechanics;

// The original attack is already committed. Graze is a separate
// noncritical Other-damage event, never a successful attack settlement.
internal sealed record NativeEquipmentGrazeRequest(NativeEquipmentMasteryContext Context,
    NativeStandardEquipmentAttackRequest Source, long ExpectedActivityRevision,
    NativeVerifiedCombatAttackRequest MissedAttack, NativeCombatEventCommand Resolution,
    NativeCombatHealthSettlementRequest Damage, string DamageType);
internal interface INativeEquipmentGrazeAuthority : INativeCombatHealthSettlementAuthority,
    INativeCombatEventAuthority
{
    // Verify actual committed ordinary miss, historical attack snapshot
    // and governing ability, exact live holding/profile and source continuity,
    // complete use history and eligibility (including constituent suppression),
    // exact typed damage grouping, current target/health/magic and all
    // dependent consequences. Persist use, damage and event together.
    // Do not replay the original attack or its payment.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeEquipmentGrazeRequest request);
}
internal sealed record NativeEquipmentGrazePlan(string Status,
    NativeEquipmentMasteryUse? Use = null, NativeCombatEventState? Events = null,
    NativeCombatHealthSettlementPlan? Damage = null, string? Reason = null);

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentGrazePlan PlanGraze(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeEquipmentGrazeRequest request, INativeEquipmentGrazeAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(magic);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentGrazePlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.graze";
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || !NativeHealthResolution.Valid(health) ||
            !NativeMagicalPersistence.Valid(magic) || actor.EncounterId != events.EncounterId ||
            r.Context is not { Phase: NativeEquipmentMasteryPhase.SettledOrdinaryMiss } context ||
            r.Source is null || r.Source.DistanceFeet is null ||
            r.MissedAttack is not { Training: { Kind: NativeCombatAttackSourceKind.Weapon } training } attack ||
            attack.EncounterId != actor.EncounterId || attack.AttackerId != actor.ActorId ||
            attack.AttackerId != context.ActorId || attack.DefenderId != context.TargetId ||
            attack.EventId != context.OriginatingAttackId || training.AbilityModifier <= 0 ||
            context.GoverningAbilityModifier != training.AbilityModifier ||
            !ValidId(attack.EventId) || !ValidId(context.EventId) || !ValidId(r.DamageType) ||
            r.Resolution is not { } checkpoint || checkpoint.EncounterId != events.EncounterId ||
            checkpoint.ActivityId != context.EventId || checkpoint.Operation != NativeCombatEventOperation.Resolve ||
            checkpoint.Outcome != NativeCombatEventOutcome.Completed || !ValidId(checkpoint.CommandId) ||
            r.Damage is not { Damage: { } damage } || !ValidId(damage.EventId) ||
            damage.EncounterId != events.EncounterId || damage.SourceId != trait ||
            damage.TargetId != context.TargetId || damage.HealthOwnerId != health.OwnerId ||
            damage.Origin != NativeDamageOriginKind.Other || damage.Attack is not null ||
            damage.AttackDisposition is not null || damage.CriticalEvidenceId is not null ||
            damage.AutomaticCriticalGrant is not null || damage.DefensiveDamageGrant is not null ||
            r.Damage.AtZero?.Critical == true ||
            damage.IncomingDamage != training.AbilityModifier)
            return Fail("invalid-input", "Exact ordinary miss and noncritical source damage required.");
        if (attack.RulesetId != catalog.RulesetId || attack.Fingerprint != catalog.Fingerprint ||
            damage.RulesetId != catalog.RulesetId || damage.Fingerprint != catalog.Fingerprint ||
            magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (r.ExpectedActivityRevision != actor.Revision || checkpoint.ExpectedRevision != events.Revision ||
            damage.ExpectedHealthRevision != health.Revision || r.Damage.ExpectedMagicRevision != magic.Revision)
            return Fail("stale-revision", "Current activity, event, health or magic state changed.");
        if (events.Stack is not { Count: >= 2 } ||
            events.Stack[^2] is not { Phase: NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed } parent ||
            parent.Opening.ActivityId != attack.EventId || parent.Opening.ActorId != actor.ActorId ||
            parent.Opening.SourceId != attack.SourceId ||
            events.Stack[^1] is not { } frame || frame.Opening.ActivityId != context.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != trait ||
            frame.Opening.Kind != NativeCombatEventKind.TriggeredEffect ||
            frame.Opening.ParentId != attack.EventId || frame.Opening.Timing != NativeCombatEventPhase.After ||
            frame.Opening.TriggerEvidenceId != parent.ResolutionEvidenceId || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "The exact triggered Graze must follow its completed miss.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted Graze before settlement.");
        var receipts = new HashSet<string>(StringComparer.Ordinal);
        if (new[] { attack.EventId, context.EventId, checkpoint.CommandId, damage.EventId }.Any(x => !receipts.Add(x)) ||
            r.Damage.AtZero is { } zero && !receipts.Add(zero.EventId) ||
            r.Damage.Concentration is null ||
            r.Damage.Concentration.Any(x => x is null || x.Evidence is not { } evidence ||
                !receipts.Add(evidence.EventId) || !receipts.Add(evidence.SaveEventId)))
            return Fail("invalid-input", "Attack, rider, damage and dependent receipts must be distinct.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, health, magic, r))
            return Fail("unauthorized", "Actual committed miss, source and complete consequences not verified.");

        var original = NativeVerifiedCombatAttack.Resolve(catalog, attack, authority);
        if (original.Status != "resolved")
            return Fail(original.Status, original.Reason ?? "Original attack unresolved.");
        if (original.Attack?.Hit != false)
            return Fail("invalid-input", "Graze requires an ordinary miss, not a hit.");
        var staged = StageMastery(projection, item, r.Source, trait, context);
        if (staged.Status != "staged" || staged.Use is not { } use)
            return Fail(staged.Status, "Graze use rejected.");
        if (staged.Effect != NativeEquipmentMasteryEffect.MissDamage ||
            staged.TargetId != damage.TargetId || staged.Magnitude != damage.IncomingDamage ||
            staged.DamageType != r.DamageType)
            return Fail("invalid-input", "Exact positive ability damage and source damage type required.");
        var settled = NativeCombatHealthSettlement.PlanDamage(catalog, health, magic, r.Damage, authority);
        if (settled.Status != "resolved" || settled.Health is null || settled.Magic is null ||
            settled.Damage is not { Attack: null })
            return Fail(settled.Status, settled.Reason ?? "Noncritical miss damage unresolved.");
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Graze completion rejected.");
        return new("resolved", use, advanced.State, settled);
    }
}
