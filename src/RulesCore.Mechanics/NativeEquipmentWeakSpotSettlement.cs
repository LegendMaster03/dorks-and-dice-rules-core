using RulesCore.Content;

namespace RulesCore.Mechanics;

// The ordinary attack's exact damage group is still unsettled. The owner
// supplies the full pre-bypass mitigation and per-entry eligible bypass,
// not a second damage application or a rewritten persistent defense.
internal sealed record NativeEquipmentWeakSpotRequest(NativeEquipmentMasteryContext Context,
    NativeStandardEquipmentAttackRequest Source, long ExpectedActivityRevision,
    NativeCombatEventCommand Resolution, NativeCombatHealthSettlementRequest Damage,
    IReadOnlyList<int> FlatBypass);
internal interface INativeEquipmentWeakSpotAuthority : INativeCombatHealthSettlementAuthority,
    INativeCombatEventAuthority
{
    // Verify actual hit and selected source, the original complete damage
    // grouping and mitigation before bypass, eligibility and exact allocation
    // of up to three bypass points, complete actor-wide use history, live
    // health/magic and all consequences. The ordinary damage authority
    // verifies the derived, non-bypassed reductions. Commit use, damage
    // receipt and event together; the parent must not replay that damage.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeEquipmentWeakSpotRequest request, NativeCombatHealthSettlementRequest adjusted);
}
internal sealed record NativeEquipmentWeakSpotPlan(string Status,
    NativeEquipmentMasteryUse? Use = null, NativeCombatEventState? Events = null,
    NativeCombatHealthSettlementPlan? Damage = null, int? BypassedReduction = null,
    string? Reason = null);

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentWeakSpotPlan PlanWeakSpot(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeEquipmentWeakSpotRequest request, INativeEquipmentWeakSpotAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(magic);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentWeakSpotPlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.weak-spot";
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || !NativeHealthResolution.Valid(health) ||
            !NativeMagicalPersistence.Valid(magic) || actor.EncounterId != events.EncounterId ||
            r.Context is not { Phase: NativeEquipmentMasteryPhase.HitBeforeMitigation } context ||
            r.Source is null || r.Source.DistanceFeet is null ||
            r.Damage is not { Damage: { Origin: NativeDamageOriginKind.Attack, Attack: { } attack } damage } ||
            damage.AttackDisposition is not (NativeDamageAttackDisposition.OrdinaryHit or NativeDamageAttackDisposition.ResolvedCriticalHit) ||
            attack.Training?.Kind != NativeCombatAttackSourceKind.Weapon ||
            attack.EncounterId != actor.EncounterId || damage.EncounterId != actor.EncounterId ||
            attack.AttackerId != actor.ActorId || context.ActorId != actor.ActorId ||
            attack.DefenderId != context.TargetId || damage.TargetId != context.TargetId ||
            attack.EventId != context.OriginatingAttackId || damage.SourceId != attack.SourceId ||
            damage.HealthOwnerId != health.OwnerId ||
            !ValidId(attack.EventId) || !ValidId(damage.EventId) || !ValidId(context.EventId) ||
            r.Resolution is not { } checkpoint || checkpoint.EncounterId != actor.EncounterId ||
            checkpoint.ActivityId != context.EventId || checkpoint.Operation != NativeCombatEventOperation.Resolve ||
            checkpoint.Outcome != NativeCombatEventOutcome.Completed || !ValidId(checkpoint.CommandId) ||
            r.FlatBypass is null || r.FlatBypass.Count > 100)
            return Fail("invalid-input", "Exact unsettled hit, damage group and bypass allocation required.");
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
            return Fail("invalid-timing", "Exact pre-mitigation rider must follow the provisional hit.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted rider first.");
        var receipts = new HashSet<string>(StringComparer.Ordinal);
        if (new[] { attack.EventId, damage.EventId, context.EventId, checkpoint.CommandId }.Any(x => !receipts.Add(x)) ||
            r.Damage.AtZero is { } zero && !receipts.Add(zero.EventId) ||
            r.Damage.Concentration is null ||
            r.Damage.Concentration.Any(x => x is null || x.Evidence is not { } evidence ||
                !receipts.Add(evidence.EventId) || !receipts.Add(evidence.SaveEventId)))
            return Fail("invalid-input", "Distinct damage, effect and dependent receipts required.");

        // A separately received defensive grant has its own verified amount
        // and applicability. Do not silently subtract from it or exclude it
        // from the authored bypass; require its exact interaction separately.
        if (damage.DefensiveDamageGrant is not null)
            return Fail("adjudication-required", "Resolve Weak Spot interaction with the separate defensive grant first.");
        var original = damage.ApplicableDamageReduction ?? [];
        if (original.Count != r.FlatBypass.Count || original.Count > 100 ||
            original.Any(x => x < 0) || r.FlatBypass.Where((x, i) => x < 0 || x > original[i]).Any())
            return Fail("invalid-input", "Each bypass must refer to an applicable flat reduction.");
        long bypass = r.FlatBypass.Sum(x => (long)x);
        if (bypass > 3)
            return Fail("invalid-input", "Weak Spot ignores at most three total points of flat reduction.");
        var adjusted = r.Damage with { Damage = damage with
            { ApplicableDamageReduction = Array.AsReadOnly(original.Select((x, i) => x - r.FlatBypass[i]).ToArray()) } };
        if (!authority.Authorizes(catalog, actor, events, projection, item, health, magic, r, adjusted))
            return Fail("unauthorized", "Exact hit, complete mitigation and bypass eligibility not verified.");
        var staged = StageMastery(projection, item, r.Source, trait, context);
        if (staged.Status != "staged" || staged.Use is not { } use)
            return Fail(staged.Status, "Weak Spot use rejected.");
        if (staged.Effect != NativeEquipmentMasteryEffect.FlatReductionBypass ||
            staged.TargetId != damage.TargetId || staged.Magnitude is not int maximum || bypass > maximum)
            return Fail("invalid-input", "Exact authored bypass required.");

        // Preserve incoming damage and percentage modification, including
        // immunity. The existing damage planner verifies the actual hit and
        // applicable critical evidence and receives the adjusted flat DR.
        var settled = NativeCombatHealthSettlement.PlanDamage(catalog, health, magic, adjusted, authority);
        if (settled.Status != "resolved" || settled.Health is null || settled.Magic is null ||
            settled.Damage?.Attack?.Attack?.Hit != true)
            return Fail(settled.Status, settled.Reason ?? "Hit damage unresolved.");
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Weak Spot completion rejected.");
        return new("resolved", use, advanced.State, settled, (int)bypass);
    }
}
