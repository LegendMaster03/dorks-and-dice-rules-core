using RulesCore.Content;

namespace RulesCore.Mechanics;

// The existing effect owner retains this typed payload alongside its shared
// timing occurrence. No independent turn clock, condition, or state store.
internal sealed record NativeEquipmentTimedOccurrence(NativeEquipmentMasteryUse Use,
    NativeEquipmentMasteryEffect Effect, string RecipientId, string? RestrictedTargetId,
    int? Magnitude, NativeEffectTimingOccurrence Timing);
internal sealed record NativeEquipmentTimedMasteryRequest(string TraitId,
    NativeEquipmentMasteryContext Context, NativeStandardEquipmentAttackRequest Source,
    long ExpectedActivityRevision, NativeCombatEventCommand Resolution,
    string EffectOccurrenceId, decimal ActivatedAtSeconds, NativeEffectBoundary Deadline,
    NativeVerifiedDamageRequest? OriginatingDamage = null,
    NativeCombatHealthSettlementPlan? SettledDamage = null);
internal interface INativeEquipmentTimedMasteryAuthority : INativeCombatActivityAuthority, INativeCombatEventAuthority
{
    // Verify actual committed damaging-hit/source receipt (including actual
    // profile and eligibility), or live preparation entitlement, complete
    // refresh history, exact current or next logical boundary as authored
    // including retained original Delay boundary, clock, unique occurrence
    // and all dependent effects. Commit the use, effect, event and any cost
    // together with the existing state owners.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeEquipmentTimedMasteryRequest request);
}
internal sealed record NativeEquipmentTimedMasteryPlan(string Status,
    NativeCombatActivityState? Activity = null, NativeCombatEventState? Events = null,
    NativeEquipmentTimedOccurrence? Occurrence = null, string? Reason = null);

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentTimedMasteryPlan PlanTimedMastery(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeEquipmentTimedMasteryRequest request,
        INativeEquipmentTimedMasteryAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentTimedMasteryPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            r.Context is not { } context || context.ActorId != actor.ActorId || r.Source is null ||
            r.Resolution is not { } checkpoint || checkpoint.EncounterId != events.EncounterId ||
            checkpoint.ActivityId != context.EventId || checkpoint.Operation != NativeCombatEventOperation.Resolve ||
            checkpoint.Outcome != NativeCombatEventOutcome.Completed || !ValidId(checkpoint.CommandId) ||
            !ValidId(r.EffectOccurrenceId) || r.ActivatedAtSeconds < 0 ||
            r.Deadline is not { } deadline || deadline.ActorId != actor.ActorId ||
            !ValidId(deadline.OccurrenceId) || !Enum.IsDefined(deadline.Phase) ||
            !ValidId(context.EventId) || checkpoint.CommandId == context.EventId ||
            r.EffectOccurrenceId == context.EventId || r.EffectOccurrenceId == checkpoint.CommandId)
            return Fail("invalid-input", "Exact effect activation, actor and logical deadline required.");
        if (r.ExpectedActivityRevision != actor.Revision || checkpoint.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Activity or event state changed.");
        if (events.Stack?.LastOrDefault() is not { } frame || frame.Opening.ActivityId != context.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != r.TraitId ||
            frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact unresolved mastery activation required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted activation first.");

        bool focus = r.TraitId == "trait.equipment.focused-strike";
        if (focus)
        {
            if (context.Phase != NativeEquipmentMasteryPhase.BeforeFocusedAttack ||
                context.TargetId is not null || context.OriginatingAttackId is not null ||
                r.OriginatingDamage is not null || r.SettledDamage is not null ||
                frame.Opening.Kind != NativeCombatEventKind.Activity || !actor.Budget.OnTurn ||
                deadline.Phase != NativeEffectBoundaryPhase.End || deadline.OccurrenceId != actor.TurnId)
                return Fail("invalid-input", "Focused Strike requires preparation on the active turn and its exact end.");
        }
        else
        {
            if (context.Phase != NativeEquipmentMasteryPhase.SettledDamagingHit || r.Source.DistanceFeet is null ||
                r.OriginatingDamage is not { Origin: NativeDamageOriginKind.Attack, Attack: { } attack } damage ||
                r.SettledDamage is not { Status: "resolved", Damage: { Status: "resolved",
                    Attack: { Attack: { Hit: true } }, Health: { State: { } }, Mitigation: { FinalDamage: int } } } ||
                damage.AttackDisposition is not (NativeDamageAttackDisposition.OrdinaryHit or NativeDamageAttackDisposition.ResolvedCriticalHit) ||
                damage.EncounterId != actor.EncounterId || attack.EncounterId != actor.EncounterId ||
                damage.RulesetId != catalog.RulesetId || damage.Fingerprint != catalog.Fingerprint ||
                attack.RulesetId != catalog.RulesetId || attack.Fingerprint != catalog.Fingerprint ||
                attack.AttackerId != actor.ActorId || attack.DefenderId != context.TargetId ||
                attack.EventId != context.OriginatingAttackId || damage.TargetId != context.TargetId ||
                damage.SourceId != attack.SourceId || attack.Training?.Kind != NativeCombatAttackSourceKind.Weapon ||
                !ValidId(damage.EventId) || !ValidId(attack.EventId) ||
                new[] { damage.EventId, attack.EventId, context.EventId, checkpoint.CommandId, r.EffectOccurrenceId }
                    .Distinct(StringComparer.Ordinal).Count() != 5 ||
                events.Stack.Count < 2 || events.Stack[^2] is not
                    { Phase: NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed } parent ||
                parent.Opening.ActivityId != attack.EventId || parent.Opening.ActorId != actor.ActorId ||
                parent.Opening.SourceId != attack.SourceId ||
                frame.Opening.Kind != NativeCombatEventKind.TriggeredEffect ||
                frame.Opening.ParentId != attack.EventId || frame.Opening.Timing != NativeCombatEventPhase.After ||
                frame.Opening.TriggerEvidenceId != damage.EventId)
                return Fail("invalid-input", "Exact completed damaging-hit receipt and triggered effect required.");
        }
        if (!authority.Authorizes(catalog, actor, events, projection, item, r))
            return Fail("unauthorized", "Activation, committed source, deadline or history not verified.");
        var staged = StageMastery(projection, item, r.Source, r.TraitId, context);
        if (staged.Status != "staged" || staged.Use is not { } use || staged.Effect is not { } effect)
            return Fail(staged.Status, "Mastery activation rejected.");
        if (effect is not (NativeEquipmentMasteryEffect.SpeedReduction or NativeEquipmentMasteryEffect.NextAttackDisadvantage or
            NativeEquipmentMasteryEffect.NextAttackAgainstTargetAdvantage or NativeEquipmentMasteryEffect.NextPhysicalCheckDisadvantage or
            NativeEquipmentMasteryEffect.FocusedAttackAdvantage))
            return Fail("invalid-input", "This receiver accepts only timed foundational effects.");
        var phase = staged.Deadline == NativeEquipmentMasteryDeadline.WielderNextStart
            ? NativeEffectBoundaryPhase.Start : NativeEffectBoundaryPhase.End;
        if (staged.Deadline == NativeEquipmentMasteryDeadline.None || deadline.Phase != phase ||
            (staged.Deadline == NativeEquipmentMasteryDeadline.WielderCurrentEnd
                ? deadline.OccurrenceId != actor.TurnId
                : deadline.OccurrenceId == actor.TurnId))
            return Fail("invalid-input", "Deadline must identify the authored logical boundary.");
        bool vex = effect == NativeEquipmentMasteryEffect.NextAttackAgainstTargetAdvantage;
        string recipient = vex || focus ? actor.ActorId : staged.TargetId!;
        if (!ValidId(recipient))
            return Fail("invalid-input", "Exact effect recipient required.");
        var timing = new NativeEffectTimingOccurrence(r.EffectOccurrenceId, actor.EncounterId, use.TraitId,
            use.EventId, recipient, context.EventId, r.ActivatedAtSeconds,
            [new("mastery-deadline", NativeEffectCriterionKind.TurnBoundary, Boundary: deadline)]);
        var occurrence = new NativeEquipmentTimedOccurrence(use, effect, recipient,
            vex ? staged.TargetId : null, staged.Magnitude, timing);
        if (focus)
        {
            if (staged.RequiredActivity != "bonus-action")
                return Fail("invalid-input", "Exact Focused Strike payment required.");
            var paid = NativeCombatCommitmentResolution.Plan(actor, events,
                new(context.EventId, actor.Revision, actor.EncounterId, actor.ActorId, actor.TurnId,
                    r.TraitId, NativeCombatActivityKind.BonusActivity, NativeCombatPayment.BonusAction),
                checkpoint, authority, authority);
            if (paid.Status != "resolved" || paid.Activity is null || paid.Events is null)
                return Fail(paid.Status, paid.Reason ?? "Preparation rejected.");
            return new("resolved", paid.Activity, paid.Events, occurrence);
        }
        var completed = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (completed.Status != "resolved" || completed.State is null)
            return Fail(completed.Status, completed.Reason ?? "Effect completion rejected.");
        return new("resolved", actor, completed.State, occurrence);
    }
}

// Exact effect application observations can be included in the existing
// NativeTurnBoundaryCommand.Effects. At roll commitment the same owner
// verifies live observations and receives the consumption handoff.
internal enum NativeEquipmentTimedUseKind { Speed, Attack, AbilityCheck, SavingThrow }
internal sealed record NativeEquipmentTimedObservation(NativeEquipmentTimedOccurrence Occurrence,
    NativeEffectTimingObservation Timing);
internal sealed record NativeEquipmentTimedUseRequest(string EncounterId, string EventId,
    string ActorId, NativeEquipmentTimedUseKind Kind, IReadOnlyList<NativeEquipmentTimedObservation> Effects,
    string? AttackTargetId = null, string? HoldingId = null, string? Ability = null,
    decimal? ApplicableSpeed = null);
internal interface INativeEquipmentTimedUseAuthority : INativeEffectTimingAuthority
{
    // Verify exact current live occurrences and complete coverage, actual
    // eligible roll commitment (not a preview), scope/actor/holding identity
    // and continuity, actual Speed before Slow, and unique consumption.
    // Commit the roll and all consumed occurrences together, even if the
    // supplied Advantage/Disadvantage cancel. No effect refresh on switching.
    bool Authorizes(NativeEquipmentTimedUseRequest request);
}
internal sealed record NativeEquipmentTimedUsePlan(string Status,
    bool Advantage = false, bool Disadvantage = false, decimal? Speed = null,
    IReadOnlyList<string>? ConsumedOccurrenceIds = null, IReadOnlyList<string>? ExpiredOccurrenceIds = null,
    string? Reason = null);

internal static class NativeEquipmentTimedUse
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    internal static NativeEquipmentTimedUsePlan Plan(NativeEquipmentTimedUseRequest request,
        INativeEquipmentTimedUseAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentTimedUsePlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!Id(r.EncounterId) || !Id(r.EventId) || !Id(r.ActorId) || !Enum.IsDefined(r.Kind) ||
            r.Effects is null || r.Effects.Count > 4096 ||
            r.Effects.Any(x => x is null || x.Occurrence is not { Use: { }, Timing: { } } || x.Timing is null) ||
            r.Effects.Select(x => x.Occurrence.Timing.Id).Distinct(StringComparer.Ordinal).Count() != r.Effects.Count ||
            (r.Kind == NativeEquipmentTimedUseKind.Attack ? !Id(r.AttackTargetId) ||
                r.HoldingId is not null && !Id(r.HoldingId) : r.AttackTargetId is not null || r.HoldingId is not null) ||
            (r.Kind is NativeEquipmentTimedUseKind.AbilityCheck or NativeEquipmentTimedUseKind.SavingThrow
                ? !Id(r.Ability) : r.Ability is not null) ||
            (r.Kind == NativeEquipmentTimedUseKind.Speed ? r.ApplicableSpeed is null or < 0 : r.ApplicableSpeed is not null))
            return Fail("invalid-input", "Exact use event, applicable context and distinct live occurrences required.");
        if (!authority.Authorizes(r))
            return Fail("unauthorized", "Complete effect and use evidence not verified.");
        var consumed = new List<string>();
        var expired = new List<string>();
        bool advantage = false, disadvantage = false;
        int slow = 0;
        foreach (var item in r.Effects)
        {
            var o = item.Occurrence;
            var use = o.Use;
            var t = o.Timing;
            bool vex = o.Effect == NativeEquipmentMasteryEffect.NextAttackAgainstTargetAdvantage;
            bool focus = o.Effect == NativeEquipmentMasteryEffect.FocusedAttackAdvantage;
            var expectedTrait = o.Effect switch
            {
                NativeEquipmentMasteryEffect.SpeedReduction => "slow",
                NativeEquipmentMasteryEffect.NextAttackDisadvantage => "sap",
                NativeEquipmentMasteryEffect.NextAttackAgainstTargetAdvantage => "vex",
                NativeEquipmentMasteryEffect.NextPhysicalCheckDisadvantage => "concussive-blow",
                NativeEquipmentMasteryEffect.FocusedAttackAdvantage => "focused-strike",
                _ => null
            };
            if (expectedTrait is null || use.TraitId != "trait.equipment." + expectedTrait ||
                t.ScopeId != r.EncounterId || item.Timing.ScopeId != r.EncounterId || item.Timing.EventId != r.EventId ||
                t.SourceId != use.TraitId || t.SourceOccurrenceId != use.EventId || t.ActivationEventId != use.EventId ||
                t.TargetId != o.RecipientId || o.RecipientId != r.ActorId ||
                (vex || focus) && o.RecipientId != use.ActorId ||
                (vex ? !Id(o.RestrictedTargetId) : o.RestrictedTargetId is not null) ||
                (o.Effect == NativeEquipmentMasteryEffect.SpeedReduction ? o.Magnitude != 10 : o.Magnitude is not null) ||
                t.Criteria is not { Count: 1 } || t.Criteria[0] is not
                    { Id: "mastery-deadline", Kind: NativeEffectCriterionKind.TurnBoundary, Boundary: { } boundary } ||
                boundary.ActorId != use.ActorId || boundary.Phase != (vex || focus
                    ? NativeEffectBoundaryPhase.End : NativeEffectBoundaryPhase.Start))
                return Fail("invalid-input", "Effect payload must match its canonical source, recipient and deadline.");
            var timing = NativeEffectTiming.Evaluate(t, item.Timing, authority);
            if (timing.Status == "terminate")
            {
                expired.Add(t.Id);
                continue;
            }
            if (timing.Status != "retain")
                return Fail(timing.Status, timing.Reason ?? "Mastery timing unresolved.");
            if (o.Effect == NativeEquipmentMasteryEffect.SpeedReduction && r.Kind == NativeEquipmentTimedUseKind.Speed)
                slow = Math.Max(slow, o.Magnitude!.Value);
            else if (r.Kind == NativeEquipmentTimedUseKind.Attack &&
                (vex && r.AttackTargetId == o.RestrictedTargetId || focus && r.HoldingId == use.HoldingId))
            {
                advantage = true;
                consumed.Add(t.Id);
            }
            else if (r.Kind == NativeEquipmentTimedUseKind.Attack && o.Effect == NativeEquipmentMasteryEffect.NextAttackDisadvantage ||
                r.Kind == NativeEquipmentTimedUseKind.AbilityCheck && r.Ability is "strength" or "dexterity" &&
                o.Effect == NativeEquipmentMasteryEffect.NextPhysicalCheckDisadvantage)
            {
                disadvantage = true;
                consumed.Add(t.Id);
            }
        }
        return new("resolved", advantage, disadvantage,
            r.ApplicableSpeed is decimal speed ? Math.Max(0m, speed - slow) : null,
            Array.AsReadOnly(consumed.ToArray()), Array.AsReadOnly(expired.ToArray()));
    }
}
