using RulesCore.Content;

namespace RulesCore.Mechanics;

// Damage is the verified critical group before this supplemental die.
// The authority verifies its complete existing composition, including any
// static or other supplemental contributions; no universal formula here.
internal sealed record NativeEquipmentViciousStrikeRequest(NativeEquipmentMasteryContext Context,
    NativeStandardEquipmentAttackRequest Source, long ExpectedActivityRevision,
    NativeCombatEventCommand Resolution, NativeCombatHealthSettlementRequest Damage,
    NativeCriticalChainRequest Critical, string SupplementalRollId, int SupplementalFace,
    string SupplementalDamageType);
internal interface INativeEquipmentViciousStrikeAuthority : INativeCombatHealthSettlementAuthority,
    INativeCombatEventAuthority, INativeCriticalAuthority
{
    // Verify actual provisional critical hit, exact critical chain and
    // original damage subtotal excluding this die, live source/profile,
    // actual independent die and damage type/grouping, complete use history
    // and modifier coverage, all dependent effects and receipt uniqueness.
    // Commit use, die, adjusted damage and event together. Never replay
    // parent damage. No unresolved other composition may be omitted.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeEquipmentViciousStrikeRequest request, NativeCombatHealthSettlementRequest adjusted);
}
internal sealed record NativeEquipmentViciousStrikePlan(string Status,
    NativeEquipmentMasteryUse? Use = null, NativeCombatEventState? Events = null,
    NativeCombatHealthSettlementPlan? Damage = null, NativeCriticalChainResult? Critical = null,
    int? SupplementalDamage = null, string? Reason = null);

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentViciousStrikePlan PlanViciousStrike(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeEquipmentViciousStrikeRequest request, INativeEquipmentViciousStrikeAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(magic);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentViciousStrikePlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.vicious-strike";
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || !NativeHealthResolution.Valid(health) ||
            !NativeMagicalPersistence.Valid(magic) || actor.EncounterId != events.EncounterId ||
            r.Context is not { Phase: NativeEquipmentMasteryPhase.HitBeforeMitigation, QualifyingCritical: true } context ||
            r.Source is null || r.Source.DistanceFeet is null ||
            r.Damage is not { Damage: { Origin: NativeDamageOriginKind.Attack, Attack: { } attack } damage } ||
            damage.AttackDisposition != NativeDamageAttackDisposition.ResolvedCriticalHit ||
            attack.Training?.Kind != NativeCombatAttackSourceKind.Weapon ||
            attack.EncounterId != actor.EncounterId || damage.EncounterId != actor.EncounterId ||
            attack.AttackerId != actor.ActorId || context.ActorId != actor.ActorId ||
            attack.DefenderId != context.TargetId || damage.TargetId != context.TargetId ||
            attack.EventId != context.OriginatingAttackId || damage.SourceId != attack.SourceId ||
            damage.HealthOwnerId != health.OwnerId || damage.IncomingDamage < 0 ||
            !ValidId(attack.EventId) || !ValidId(damage.EventId) || !ValidId(context.EventId) ||
            !ValidId(damage.CriticalEvidenceId) || !ValidId(r.SupplementalRollId) ||
            !ValidId(r.SupplementalDamageType) ||
            r.Critical is not { Scope: NativeCriticalRollScope.Attack, InitialQualifies: true } chain ||
            chain.EncounterId != actor.EncounterId || chain.RollEventId != attack.EventId ||
            chain.ActorId != actor.ActorId || chain.TargetId != context.TargetId ||
            chain.CriticalThreatMinimum != attack.CriticalThreatMinimum ||
            r.Resolution is not { } checkpoint || checkpoint.EncounterId != actor.EncounterId ||
            checkpoint.ActivityId != context.EventId || checkpoint.Operation != NativeCombatEventOperation.Resolve ||
            checkpoint.Outcome != NativeCombatEventOutcome.Completed || !ValidId(checkpoint.CommandId))
            return Fail("invalid-input", "Exact unresolved critical hit, source and supplemental die required.");
        if (attack.RulesetId != catalog.RulesetId || attack.Fingerprint != catalog.Fingerprint ||
            damage.RulesetId != catalog.RulesetId || damage.Fingerprint != catalog.Fingerprint ||
            magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != checkpoint.ExpectedRevision ||
            health.Revision != damage.ExpectedHealthRevision || magic.Revision != r.Damage.ExpectedMagicRevision)
            return Fail("stale-revision", "Current activity, event, health or magic state changed.");
        if (events.Stack is not { Count: >= 2 } ||
            events.Stack[^2] is not { Phase: NativeCombatEventPhase.During } parent ||
            parent.Opening.ActivityId != attack.EventId || parent.Opening.ActorId != actor.ActorId ||
            parent.Opening.SourceId != attack.SourceId ||
            events.Stack[^1] is not { } frame || frame.Opening.ActivityId != context.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != trait ||
            frame.Opening.Kind != NativeCombatEventKind.TriggeredEffect ||
            frame.Opening.ParentId != attack.EventId || frame.Opening.Timing != NativeCombatEventPhase.During ||
            frame.Opening.TriggerEvidenceId != parent.ProvisionalEvidenceId || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact pre-mitigation critical rider required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted rider first.");
        var receipts = new HashSet<string>(StringComparer.Ordinal);
        if (new[] { attack.EventId, damage.EventId, context.EventId, checkpoint.CommandId,
                r.SupplementalRollId, damage.CriticalEvidenceId! }.Any(x => !receipts.Add(x)) ||
            r.Damage.AtZero is { } zero && !receipts.Add(zero.EventId) ||
            r.Damage.Concentration is null ||
            r.Damage.Concentration.Any(x => x is null || x.Evidence is not { } evidence ||
                !receipts.Add(evidence.EventId) || !receipts.Add(evidence.SaveEventId)))
            return Fail("invalid-input", "Distinct critical, attack, die, damage and dependent receipts required.");

        var staged = StageMastery(projection, item, r.Source, trait, context);
        if (staged.Status != "staged" || staged.Use is not { } use)
            return Fail(staged.Status, "Vicious Strike use rejected.");
        if (staged.Effect != NativeEquipmentMasteryEffect.SupplementalCriticalDie ||
            staged.TargetId != damage.TargetId || staged.Magnitude is not int sides ||
            r.SupplementalFace < 1 || r.SupplementalFace > sides ||
            staged.DamageType != r.SupplementalDamageType)
            return Fail("invalid-input", "Roll exactly one die of the selected base weapon die size and source damage type.");
        if (NativeTraitAttackEffects.AddSupplementalDie(damage.IncomingDamage, sides,
                r.SupplementalFace) is not int total)
            return Fail("invalid-input", "Supplemental die or damage exceeds numeric limits.");
        // Preserve the verified subtotal, mitigation and identity. Add one
        // actual die face once, regardless of single or double critical tier.
        var adjusted = r.Damage with { Damage = damage with { IncomingDamage = total } };
        if (!authority.Authorizes(catalog, actor, events, projection, item, health, magic, r, adjusted))
            return Fail("unauthorized", "Actual critical composition, independent die or consequence evidence not verified.");
        var rolled = NativeVerifiedCombatAttack.Resolve(catalog, attack, authority);
        if (rolled.Status != "critical-resolution-required" || rolled.Attack is not { Hit: true, NaturalDie: int face } ||
            face != chain.InitialNaturalFace)
            return Fail("invalid-input", "Exact qualifying critical hit must match the selected natural face.");
        var critical = NativeCriticalResolution.Resolve(chain, authority);
        if (critical.Status != "resolved")
            return Fail(critical.Status, critical.Reason ?? "Critical chain unresolved.");
        if (critical.Direction != NativeCriticalDirection.Success || critical.Tier is not (1 or 2) ||
            critical.Outcome is not (NativeCriticalOutcome.OrdinaryCritical or NativeCriticalOutcome.BaseDiceDamage))
            return Fail("adjudication-required", "Direct-zero or other exceptional critical consequences require their own receiving.");
        var settled = NativeCombatHealthSettlement.PlanDamage(catalog, health, magic, adjusted, authority);
        if (settled.Status != "resolved" || settled.Health is null || settled.Magic is null)
            return Fail(settled.Status, settled.Reason ?? "Critical damage unresolved.");
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Vicious Strike completion rejected.");
        return new("resolved", use, advanced.State, settled, critical, r.SupplementalFace);
    }
}
