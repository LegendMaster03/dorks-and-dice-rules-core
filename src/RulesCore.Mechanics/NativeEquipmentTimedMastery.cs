using RulesCore.Content;

namespace RulesCore.Mechanics;

// The existing effect owner retains this typed payload alongside its shared
// timing occurrence. No independent turn clock, condition, or state store.
public sealed record NativeEquipmentTimedOccurrence(NativeEquipmentMasteryUse Use,
    NativeEquipmentMasteryEffect Effect, string RecipientId, string? RestrictedTargetId,
    int? Magnitude, NativeEffectTimingOccurrence Timing, string? ReleaseFootprintId = null);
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

// Child settlements and releases are historical evidence, never new
// damage or inventory requests. For a projectile, the item argument is the
// actual historical holding at release, not a claim of continued custody.
internal sealed record NativeTimedProjectileEvidence(NativeProjectileReleaseReceipt Release,
    NativeProjectileHitPlan Settlement);
internal sealed record NativeEquipmentTimedTechniqueRequest(
    NativeEquipmentTechniqueCommitmentPlan Commitment, NativeEquipmentTechniqueChild Child,
    NativeEquipmentTechniqueAttackPlan? SettledAttack, NativeVerifiedDamageRequest OriginatingDamage,
    NativeEquipmentTechniqueOutcomeContext Context, NativeStandardEquipmentAttackRequest Source,
    long ExpectedActivityRevision, NativeCombatEventCommand Resolution,
    string EffectOccurrenceId, decimal ActivatedAtSeconds, NativeEffectBoundary Deadline,
    NativeTimedProjectileEvidence? Projectile = null);
internal interface INativeEquipmentTimedTechniqueAuthority : INativeCombatEventAuthority
{
    // Verify exact actual committed declaration, consumed child and historical
    // damaging hit trigger, source/profile continuity, actual historical
    // release and consumed expenditure where applicable, complete use history,
    // next logical start (including Delay), clock and unique occurrence.
    // Commit use, event and effect with the existing effect owner; no second
    // attack, damage, condition or action resource transition.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeEquipmentTimedTechniqueRequest request);
}

// Suppression receives an ordinary terminal projectile outcome, including a
// miss without a damage receipt. Use the same existing effect/event owner.
internal sealed record NativeEquipmentSuppressionRequest(
    NativeEquipmentTechniqueCommitmentPlan Commitment, NativeEquipmentTechniqueChild Child,
    NativeTimedProjectileEvidence Projectile, NativeEquipmentTechniqueOutcomeContext Context,
    NativeStandardEquipmentAttackRequest Source, long ExpectedActivityRevision,
    NativeCombatEventCommand Resolution, string EffectOccurrenceId,
    decimal ActivatedAtSeconds, NativeEffectBoundary Deadline);
internal interface INativeEquipmentSuppressionAuthority : INativeCombatEventAuthority
{
    // Verify actual committed declaration, historical release and exact
    // consumed terminal ordinary hit/miss, source, target awareness and actual
    // occupied footprint at the outcome; complete history, effect identity,
    // next logical start and clock. Atomically commit the outcome receipt and
    // timed occurrence with the existing owner. No second payment or damage.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem historicalItem, NativeEquipmentSuppressionRequest request);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentTimedMasteryPlan PlanSuppression(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeEquipmentSuppressionRequest request,
        INativeEquipmentSuppressionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentTimedMasteryPlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.suppressive-shot";
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            r.Commitment is not { Status: "resolved", Technique: { Status: "staged", Use: { } activation,
                RequiredActivity: "replace-attack", RequiresBonusAction: false, Source: { } declared,
                Steps: { Count: 1 } steps, OrdinaryAttackCommitment: { Verified: true, OpportunityIds: { Count: 1 } } },
                Children: { Count: 1 } children } ||
            activation.TraitId != trait || activation.ActorId != actor.ActorId ||
            r.Child is not { } child || children[0] != child || child.Step != steps[0] ||
            child.StepIndex != 0 || child.TraitId != trait || child.ActorId != actor.ActorId ||
            child.ParentOperationId != activation.OperationId || child.DeclarationEventId != activation.EventId ||
            child.HoldingId != activation.HoldingId || child.HoldingRevision != activation.HoldingRevision ||
            child.HoldingId != item.HoldingId || child.HoldingRevision > item.Revision ||
            child.Step.ProfileId != activation.ProfileId || child.Step.ProfileId != declared.ProfileId ||
            child.Step.Kind != NativeEquipmentTechniqueStepKind.Attack || child.Step.SharesPriorProjectile ||
            child.Step.OmitPositiveAbilityDamage || child.Step.IncomingDamageCap is not null ||
            child.Step.UnescalatedSupplementalDiceOnHit is not null || child.Step.SupplementalDamageType is not null ||
            r.Projectile is not { Release: { Child: { } releasedChild, Ammunition: { Status: "staged",
                Before: { } before, After: { }, ProjectilesExpended: > 0, RequiresAttackCommitment: true } ammo } release,
                Settlement: { Status: "resolved", ConsumedChild: { } settledChild,
                    Attack: { Status: "resolved", Attack: { Hit: bool hit } }, Events: { } settledEvents } outcome } ||
            releasedChild != child || settledChild != child || release.EncounterId != actor.EncounterId ||
            release.ActorId != actor.ActorId || release.SourceId != trait || release.AttackEventId != child.ChildEventId ||
            release.TargetId != child.Step.TargetId || release.ProfileId != child.Step.ProfileId ||
            release.ThrownWeapon is not null || release.Entangling is not null || release.SharedDelivery is not null ||
            ammo.OperationId == Guid.Empty || ammo.OperationId == activation.OperationId ||
            outcome.ConsumedReleaseOperationId != ammo.OperationId || ammo.ActorId != actor.ActorId ||
            ammo.AttackEventId != child.ChildEventId || ammo.ProfileId != release.ProfileId ||
            before.HoldingId != item.HoldingId || before.HoldingRevision != item.Revision ||
            before.WeaponDefinition != item.Definition ||
            (hit ? outcome.Damage is not { Status: "resolved", Health: { }, Magic: { } } : outcome.Damage is not null) ||
            settledEvents.EncounterId != actor.EncounterId || settledEvents.Revision >= events.Revision ||
            settledEvents.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.After,
                Outcome: NativeCombatEventOutcome.Completed, ResolutionEvidenceId: { } terminalEvidence } terminal ||
            terminal.Opening.ActivityId != child.ChildEventId || terminal.Opening.ActorId != actor.ActorId ||
            terminal.Opening.SourceId != trait || terminal.Opening.ParentId != child.DeclarationEventId ||
            !ValidId(terminalEvidence) ||
            r.Context is not { StepIndex: 0 } context || context.ActorId != actor.ActorId ||
            context.AttackEventId != child.ChildEventId || context.TargetId != child.Step.TargetId ||
            context.Hit != hit || context.OrdinaryMissVerified == hit || !hit && context.DamagingHit ||
            r.Source is not { DistanceFeet: >= 0 } || (r.Source with { DistanceFeet = null }) != declared ||
            release.NormalRangeFeet is not > 0 || r.Source.DistanceFeet > release.NormalRangeFeet ||
            r.Resolution is not { Operation: NativeCombatEventOperation.Resolve,
                Outcome: NativeCombatEventOutcome.Completed } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || checkpoint.ActivityId != context.EventId ||
            r.Deadline is not { Phase: NativeEffectBoundaryPhase.Start } deadline ||
            deadline.ActorId != actor.ActorId || !ValidId(deadline.OccurrenceId) ||
            deadline.OccurrenceId == actor.TurnId || r.ActivatedAtSeconds < 0)
            return Fail("invalid-input", "Exact committed ordinary projectile outcome and next wielder start required.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != checkpoint.ExpectedRevision)
            return Fail("stale-revision", "Current activity or event state changed.");
        if (events.Stack is not { Count: >= 3 } ||
            events.Stack[^3] is not { Phase: NativeCombatEventPhase.During } declaration ||
            declaration.Opening.ActivityId != child.DeclarationEventId ||
            declaration.Opening.ActorId != actor.ActorId || declaration.Opening.SourceId != trait ||
            events.Stack[^2] is not { Phase: NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed } parent ||
            parent.Opening != terminal.Opening || parent.ResolutionEvidenceId != terminalEvidence ||
            events.Stack[^1] is not { } frame || frame.Opening.ActivityId != context.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != trait ||
            frame.Opening.Kind != NativeCombatEventKind.TriggeredEffect ||
            frame.Opening.ParentId != child.ChildEventId || frame.Opening.Timing != NativeCombatEventPhase.After ||
            frame.Opening.TriggerEvidenceId != terminalEvidence || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact triggered outcome must follow its terminal child.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted suppression first.");
        var receipts = new[] { child.DeclarationEventId, child.ChildEventId, release.ReleaseCommandId,
            release.ReleaseEvidenceId, terminalEvidence, context.EventId, checkpoint.CommandId, r.EffectOccurrenceId };
        if (receipts.Any(x => !ValidId(x)) || receipts.Distinct(StringComparer.Ordinal).Count() != receipts.Length)
            return Fail("invalid-input", "Distinct release, terminal, outcome and effect receipts required.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, r))
            return Fail("unauthorized", "Actual ordinary outcome, awareness, footprint and deadline not verified.");
        var staged = StageTechniqueOutcome(r.Commitment.Technique!, context);
        if (staged.Status != "staged" || staged.Use is not { } use)
            return Fail(staged.Status, "Suppression outcome rejected.");
        if (staged.Effect != NativeEquipmentTechniqueOutcomeEffect.NextAttackDisadvantageUntilVoluntaryDeparture ||
            staged.TargetId != context.TargetId || staged.Deadline != NativeEquipmentMasteryDeadline.WielderNextStart ||
            !ValidId(staged.ReleaseFootprintId))
            return Fail("invalid-input", "Exact scoped suppression outcome required.");
        var selected = ResolveVerifiedItemAttackProfile(projection, item, r.Source);
        if (selected.Status != "resolved" || selected.Profile is not { } profile)
            return Fail(selected.Status, "Historical release profile unavailable.");
        if (profile.Delivery != "projectile" || profile.ProfileId != release.ProfileId ||
            profile.DamageType != release.DamageType || profile.Defense != release.Defense ||
            profile.NormalRangeFeet != release.NormalRangeFeet || profile.DistanceBand != "normal" ||
            profile.Training?.Traits.Traits.Any(x => x.TraitId == trait && x.Status == "available") != true)
            return Fail("ineligible", "Exact eligible historical source required.");
        var timing = new NativeEffectTimingOccurrence(r.EffectOccurrenceId, actor.EncounterId, trait,
            use.EventId, context.TargetId, use.EventId, r.ActivatedAtSeconds,
            [new("mastery-deadline", NativeEffectCriterionKind.TurnBoundary, Boundary: deadline)]);
        var occurrence = new NativeEquipmentTimedOccurrence(use,
            NativeEquipmentMasteryEffect.NextAttackDisadvantageUntilVoluntaryDeparture,
            context.TargetId, null, null, timing, staged.ReleaseFootprintId);
        var completed = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (completed.Status != "resolved" || completed.State is null)
            return Fail(completed.Status, completed.Reason ?? "Effect completion rejected.");
        return new("resolved", actor, completed.State, occurrence);
    }

    internal NativeEquipmentTimedMasteryPlan PlanTimedTechnique(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeEquipmentTimedTechniqueRequest request,
        INativeEquipmentTimedTechniqueAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentTimedMasteryPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        bool ranged = r.Projectile is not null;
        if (ranged == (r.SettledAttack is not null))
            return Fail("invalid-input", "Exactly one committed melee or projectile settlement required.");
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            r.Commitment is not { Status: "resolved", Technique: { Status: "staged", Use: { } activation,
                Source: { } declared, Steps: { Count: 1 } steps, RequiredActivity: "replace-attack",
                RequiresBonusAction: false }, Children: { Count: 1 } children } ||
            activation.TraitId is not ("trait.equipment.hamstring" or "trait.equipment.reeling-blow") ||
            r.Child is not { } child || children[0] != child || child.Step != steps[0] ||
            child.Step.Kind != NativeEquipmentTechniqueStepKind.Attack || child.StepIndex != 0 ||
            child.TraitId != activation.TraitId || child.ParentOperationId != activation.OperationId ||
            child.DeclarationEventId != activation.EventId || child.ActorId != actor.ActorId ||
            activation.ActorId != actor.ActorId || child.HoldingId != item.HoldingId ||
            activation.HoldingId != item.HoldingId || child.HoldingRevision != item.Revision ||
            activation.HoldingRevision != item.Revision || child.Step.ProfileId != activation.ProfileId ||
            child.Step.ProfileId != declared.ProfileId ||
            r.Context is not { Hit: true, DamagingHit: true, StepIndex: 0 } context ||
            context.ActorId != actor.ActorId || context.AttackEventId != child.ChildEventId ||
            context.TargetId != child.Step.TargetId ||
            (!ranged && (r.SettledAttack is not { Status: "resolved", ConsumedChild: { } consumed,
                Attack: { Attack: { Hit: true } }, Damage: { Status: "resolved", Damage: { Status: "resolved",
                    Attack: { Attack: { Hit: true } }, Health: { State: { } }, Mitigation: { FinalDamage: int } } } } ||
                consumed != child)) ||
            r.OriginatingDamage is not { Origin: NativeDamageOriginKind.Attack, Attack: { } attack } damage ||
            damage.AttackDisposition is not (NativeDamageAttackDisposition.OrdinaryHit or NativeDamageAttackDisposition.ResolvedCriticalHit) ||
            damage.EncounterId != actor.EncounterId || attack.EncounterId != actor.EncounterId ||
            attack.EventId != child.ChildEventId || attack.AttackerId != actor.ActorId ||
            attack.DefenderId != context.TargetId || damage.TargetId != context.TargetId ||
            attack.SourceId != child.TraitId || damage.SourceId != child.TraitId ||
            attack.AttackKind != (ranged ? "ranged" : "melee") || attack.Training?.Kind != NativeCombatAttackSourceKind.Weapon ||
            r.Source is null || r.Source.DistanceFeet is null or < 0 ||
            (r.Source with { DistanceFeet = null }) != declared ||
            r.Resolution is not { Operation: NativeCombatEventOperation.Resolve,
                Outcome: NativeCombatEventOutcome.Completed } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || checkpoint.ActivityId != context.EventId ||
            !ValidId(r.EffectOccurrenceId) || r.ActivatedAtSeconds < 0 ||
            r.Deadline is not { Phase: NativeEffectBoundaryPhase.Start } deadline ||
            deadline.ActorId != actor.ActorId || !ValidId(deadline.OccurrenceId) ||
            deadline.OccurrenceId == actor.TurnId)
            return Fail("invalid-input", "Exact paid child, damaging hit and next wielder start required.");
        bool thrown = r.Projectile?.Release?.ThrownWeapon is not null;
        if (ranged && (r.Projectile is not { Release: { Child: { } releasedChild } release,
                Settlement: { Status: "resolved", ConsumedChild: { } settledChild,
                    Attack: { Attack: { Hit: true } }, Damage: { Status: "resolved", Damage: { Status: "resolved",
                        Attack: { Attack: { Hit: true } }, Health: { State: { } }, Mitigation: { FinalDamage: int } } } } outcome } ||
            releasedChild != child || settledChild != child ||
            (thrown
                ? release.Ammunition is not null || release.ThrownWeapon is not { } weapon ||
                    weapon.OperationId == Guid.Empty || weapon.OperationId == activation.OperationId ||
                    outcome.ConsumedReleaseOperationId != weapon.OperationId ||
                    weapon.HoldingId != item.HoldingId || weapon.ExpectedHoldingRevision != item.Revision ||
                    !ValidId(weapon.ReleasedOccurrenceId)
                : release.Ammunition is not { Status: "staged", Before: { } before, After: { },
                    ProjectilesExpended: > 0, RequiresAttackCommitment: true } ammo ||
                    outcome.ConsumedReleaseOperationId != ammo.OperationId ||
                    ammo.OperationId == Guid.Empty || ammo.OperationId == activation.OperationId ||
                    ammo.AttackEventId != child.ChildEventId || ammo.ActorId != actor.ActorId ||
                    ammo.ProfileId != child.Step.ProfileId || before.HoldingId != item.HoldingId ||
                    before.HoldingRevision != item.Revision || before.WeaponDefinition != item.Definition) ||
            release.EncounterId != actor.EncounterId || release.ActorId != actor.ActorId ||
            release.AttackEventId != child.ChildEventId || release.SourceId != child.TraitId ||
            release.TargetId != child.Step.TargetId || release.ProfileId != child.Step.ProfileId ||
            !ValidId(release.DamageType) || release.Defense is not ("normal" or "touch") ||
            attack.DefenseProfile != (release.Defense == "normal" ? NativeDefenseProfile.Normal : NativeDefenseProfile.Touch) ||
            release.NormalRangeFeet is not > 0 || r.Source.DistanceFeet > release.NormalRangeFeet ||
            release.SharedDelivery is not null || release.Entangling is not null ||
            child.Step.SharesPriorProjectile || child.Step.IncomingDamageCap is not null || child.Step.OmitPositiveAbilityDamage))
            return Fail("invalid-input", "Exact committed independent ranged expenditure and settled hit required.");
        if (attack.RulesetId != catalog.RulesetId || attack.Fingerprint != catalog.Fingerprint ||
            damage.RulesetId != catalog.RulesetId || damage.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (r.ExpectedActivityRevision != actor.Revision || checkpoint.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Activity or event state changed.");
        if (events.Stack is not { Count: >= 3 } ||
            events.Stack[^3] is not { Phase: NativeCombatEventPhase.During } declaration ||
            declaration.Opening.ActivityId != child.DeclarationEventId ||
            declaration.Opening.ActorId != actor.ActorId || declaration.Opening.SourceId != child.TraitId ||
            events.Stack[^2] is not { Phase: NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed } parent ||
            parent.Opening.ActivityId != child.ChildEventId || parent.Opening.ActorId != actor.ActorId ||
            parent.Opening.SourceId != child.TraitId || parent.Opening.ParentId != child.DeclarationEventId ||
            events.Stack[^1] is not { } frame || frame.Opening.ActivityId != context.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != child.TraitId ||
            frame.Opening.Kind != NativeCombatEventKind.TriggeredEffect ||
            frame.Opening.ParentId != child.ChildEventId || frame.Opening.Timing != NativeCombatEventPhase.After ||
            frame.Opening.TriggerEvidenceId != damage.EventId || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact triggered outcome must follow the settled child.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted outcome first.");
        var receipts = new[] { child.DeclarationEventId, child.ChildEventId, damage.EventId,
            context.EventId, checkpoint.CommandId, r.EffectOccurrenceId };
        if (r.Projectile is { } rangedEvidence)
            receipts = receipts.Concat(new[] { rangedEvidence.Release.ReleaseCommandId,
                rangedEvidence.Release.ReleaseEvidenceId }).ToArray();
        if (receipts.Any(x => !ValidId(x)) || receipts.Distinct(StringComparer.Ordinal).Count() != receipts.Length)
            return Fail("invalid-input", "Distinct attack, damage, outcome and effect receipts required.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, r))
            return Fail("unauthorized", "Actual committed damaging hit, source and deadline not verified.");
        var staged = StageTechniqueOutcome(r.Commitment.Technique!, context);
        if (staged.Status != "staged" || staged.Use is not { } use)
            return Fail(staged.Status, "Technique outcome rejected.");
        if (child.TraitId == NativeMovementSpeedTrait.Hamstring &&
            !NativeMovementSpeedTrait.TryRead(catalog, child.TraitId, out _))
            return Fail("mastery-effect-unresolved", "Current canonical Speed effect required.");
        if (child.TraitId == "trait.equipment.reeling-blow" &&
            NativeTraitActivityDefenseEffects.Restriction(catalog, child.TraitId) != NativeEquipmentTimedUseKind.Reaction)
            return Fail("mastery-effect-unresolved", "Current canonical activity restriction required.");
        var effect = child.TraitId == "trait.equipment.hamstring"
            ? NativeEquipmentMasteryEffect.HalfSpeed : NativeEquipmentMasteryEffect.PreventReactions;
        if (staged.Effect != (effect == NativeEquipmentMasteryEffect.HalfSpeed
                ? NativeEquipmentTechniqueOutcomeEffect.HalfSpeed : NativeEquipmentTechniqueOutcomeEffect.PreventReactions) ||
            staged.TargetId != context.TargetId || staged.Deadline != NativeEquipmentMasteryDeadline.WielderNextStart)
            return Fail("invalid-input", "Exact authored timed outcome required.");
        var live = ResolveVerifiedItemAttackProfile(projection, item, r.Source);
        if (live.Status != "resolved" || live.Profile is not { } profile)
            return Fail(live.Status, "Verified attack profile unavailable.");
        if (profile.Delivery != (thrown ? "thrown" : ranged ? "projectile" : "melee") || profile.ProfileId != child.Step.ProfileId ||
            (r.Projectile is { } evidence && (profile.DistanceBand != "normal" ||
                profile.DamageType != evidence.Release.DamageType || profile.Defense != evidence.Release.Defense ||
                profile.NormalRangeFeet != evidence.Release.NormalRangeFeet)) ||
            profile.Training?.Traits.Traits.Any(x => x.TraitId == child.TraitId && x.Status == "available") != true)
            return Fail("ineligible", "Exact eligible source required.");
        var timing = new NativeEffectTimingOccurrence(r.EffectOccurrenceId, actor.EncounterId, child.TraitId,
            use.EventId, context.TargetId, use.EventId, r.ActivatedAtSeconds,
            [new("mastery-deadline", NativeEffectCriterionKind.TurnBoundary, Boundary: deadline)]);
        var occurrence = new NativeEquipmentTimedOccurrence(use, effect, context.TargetId, null, null, timing);
        var completed = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (completed.Status != "resolved" || completed.State is null)
            return Fail(completed.Status, completed.Reason ?? "Effect completion rejected.");
        return new("resolved", actor, completed.State, occurrence);
    }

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
public enum NativeEquipmentTimedUseKind { Speed, Attack, AbilityCheck, SavingThrow, Reaction, VoluntaryMovement, MovementDeparture }
// Actual completed movement segment and its verified vacated original
// footprints, not a planned path, pre-movement guard or a coordinate inference.
public sealed record NativeEquipmentMovementDeparture(NativeCombatMovementCause Cause,
    string EvidenceId, IReadOnlyList<string> VacatedFootprintIds);
public sealed record NativeEquipmentTimedObservation(NativeEquipmentTimedOccurrence Occurrence,
    NativeEffectTimingObservation Timing);
public sealed record NativeEquipmentTimedUseRequest(string EncounterId, string EventId,
    string ActorId, NativeEquipmentTimedUseKind Kind, IReadOnlyList<NativeEquipmentTimedObservation> Effects,
    string? AttackTargetId = null, string? HoldingId = null, string? Ability = null,
    decimal? ApplicableSpeed = null, NativeEquipmentMovementDeparture? Departure = null);
public interface INativeEquipmentTimedUseAuthority : INativeEffectTimingAuthority
{
    // Verify exact current live occurrences and complete coverage, actual
    // eligible roll commitment (not a preview), scope/actor/holding identity
    // and continuity, actual Speed before Slow, and unique consumption.
    // Commit the roll and all consumed occurrences together, even if the
    // supplied Advantage/Disadvantage cancel. A MovementDeparture verifies
    // actual completed legal movement, exact cause and complete original
    // footprints vacated; commit consumption with movement, not a preview.
    // No effect refresh on switching.
    bool Authorizes(NativeEquipmentTimedUseRequest request);
}
public sealed record NativeEquipmentTimedUsePlan(string Status,
    bool Advantage = false, bool Disadvantage = false, decimal? Speed = null,
    IReadOnlyList<string>? ConsumedOccurrenceIds = null, IReadOnlyList<string>? ExpiredOccurrenceIds = null,
    string? Reason = null, bool ReactionsPrevented = false, bool VoluntaryMovementPrevented = false,
    IReadOnlyList<NativeActiveTraitRollObservation>? ActiveTraitRollOccurrences = null);

internal static class NativeEquipmentTimedUse
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    internal static NativeEquipmentTimedUsePlan Plan(NativeEquipmentTimedUseRequest request,
        INativeEquipmentTimedUseAuthority authority, NativeCatalogSnapshot? catalog = null,
        IReadOnlyList<NativeMovementSpeedTraitComponent>? verifiedOtherSpeedComponents = null)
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
            (r.Kind == NativeEquipmentTimedUseKind.Speed ? r.ApplicableSpeed is null or < 0 : r.ApplicableSpeed is not null) ||
            (r.Kind == NativeEquipmentTimedUseKind.MovementDeparture
                ? r.Departure is not { } departure || !Enum.IsDefined(departure.Cause) ||
                    !Id(departure.EvidenceId) || departure.VacatedFootprintIds is not { Count: <= 4096 } footprints ||
                    footprints.Any(id => !Id(id)) || footprints.Distinct(StringComparer.Ordinal).Count() != footprints.Count
                : r.Departure is not null))
            return Fail("invalid-input", "Exact use event, applicable context and distinct live occurrences required.");
        if (!authority.Authorizes(r))
            return Fail("unauthorized", "Complete effect and use evidence not verified.");
        var consumed = new List<string>();
        var expired = new List<string>();
        bool advantage = false, disadvantage = false;
        var speedComponents = (verifiedOtherSpeedComponents ?? []).ToList();
        if (r.Kind != NativeEquipmentTimedUseKind.Speed && speedComponents.Count != 0)
            return Fail("invalid-input", "Speed components require a Speed observation.");
        bool reactionsPrevented = false, movementPrevented = false;
        foreach (var item in r.Effects)
        {
            var o = item.Occurrence;
            var use = o.Use;
            var t = o.Timing;
            bool vex = o.Effect == NativeEquipmentMasteryEffect.NextAttackAgainstTargetAdvantage;
            bool focus = o.Effect == NativeEquipmentMasteryEffect.FocusedAttackAdvantage;
            bool suppression = o.Effect == NativeEquipmentMasteryEffect.NextAttackDisadvantageUntilVoluntaryDeparture;
            var expectedTrait = o.Effect switch
            {
                NativeEquipmentMasteryEffect.SpeedReduction => "slow",
                NativeEquipmentMasteryEffect.NextAttackDisadvantage => "sap",
                NativeEquipmentMasteryEffect.NextAttackAgainstTargetAdvantage => "vex",
                NativeEquipmentMasteryEffect.NextPhysicalCheckDisadvantage => "concussive-blow",
                NativeEquipmentMasteryEffect.FocusedAttackAdvantage => "focused-strike",
                NativeEquipmentMasteryEffect.HalfSpeed => "hamstring",
                NativeEquipmentMasteryEffect.PreventReactions => "reeling-blow",
                NativeEquipmentMasteryEffect.PreventVoluntaryMovement => "pike-wall",
                NativeEquipmentMasteryEffect.NextAttackDisadvantageUntilVoluntaryDeparture => "suppressive-shot",
                _ => null
            };
            if (expectedTrait is null || use.TraitId != "trait.equipment." + expectedTrait ||
                t.ScopeId != r.EncounterId || item.Timing.ScopeId != r.EncounterId || item.Timing.EventId != r.EventId ||
                t.SourceId != use.TraitId || t.SourceOccurrenceId != use.EventId || t.ActivationEventId != use.EventId ||
                t.TargetId != o.RecipientId || o.RecipientId != r.ActorId ||
                (vex || focus) && o.RecipientId != use.ActorId ||
                (vex ? !Id(o.RestrictedTargetId) : o.RestrictedTargetId is not null) ||
                (o.Effect == NativeEquipmentMasteryEffect.SpeedReduction ? o.Magnitude != 10 : o.Magnitude is not null) ||
                (suppression ? !Id(o.ReleaseFootprintId) || o.RecipientId == use.ActorId : o.ReleaseFootprintId is not null) ||
                (o.Effect is NativeEquipmentMasteryEffect.HalfSpeed or NativeEquipmentMasteryEffect.PreventReactions or
                    NativeEquipmentMasteryEffect.NextAttackDisadvantageUntilVoluntaryDeparture &&
                    (use.ParentActivationOperationId is null || use.ConstituentStepIndex != 0 ||
                        !Id(use.OriginatingAttackId) || use.OptionalAttackRider || use.OncePerRefresh)) ||
                (o.Effect == NativeEquipmentMasteryEffect.PreventVoluntaryMovement &&
                    (!Id(use.OriginatingAttackId) || use.OptionalAttackRider || use.OncePerRefresh ||
                        use.ParentActivationOperationId is not null || o.RecipientId == use.ActorId)) ||
                t.Criteria is not { Count: 1 } || t.Criteria[0] is not
                    { Id: "mastery-deadline", Kind: NativeEffectCriterionKind.TurnBoundary, Boundary: { } boundary } ||
                boundary.ActorId != (o.Effect == NativeEquipmentMasteryEffect.PreventVoluntaryMovement ? o.RecipientId : use.ActorId) ||
                boundary.Phase != (vex || focus || o.Effect == NativeEquipmentMasteryEffect.PreventVoluntaryMovement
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
            if (r.Kind == NativeEquipmentTimedUseKind.Speed &&
                o.Effect is NativeEquipmentMasteryEffect.SpeedReduction or NativeEquipmentMasteryEffect.HalfSpeed)
            {
                if (!NativeMovementSpeedTrait.TryRead(catalog, use.TraitId, out var component))
                    return Fail("mastery-effect-unresolved", "Current canonical Speed effect required.");
                speedComponents.Add(component);
            }
            else if ((o.Effect == NativeEquipmentMasteryEffect.PreventReactions && r.Kind == NativeEquipmentTimedUseKind.Reaction) ||
                (o.Effect == NativeEquipmentMasteryEffect.PreventVoluntaryMovement && r.Kind == NativeEquipmentTimedUseKind.VoluntaryMovement))
            {
                if (NativeTraitActivityDefenseEffects.Restriction(catalog, use.TraitId) != r.Kind)
                    return Fail("mastery-effect-unresolved", "Current canonical activity restriction required.");
                reactionsPrevented |= r.Kind == NativeEquipmentTimedUseKind.Reaction;
                movementPrevented |= r.Kind == NativeEquipmentTimedUseKind.VoluntaryMovement;
            }
            else if (NativeTraitRollMode.Supports(use.TraitId) &&
                r.Kind is NativeEquipmentTimedUseKind.Attack or NativeEquipmentTimedUseKind.AbilityCheck or
                    NativeEquipmentTimedUseKind.SavingThrow)
            {
                if (!NativeTraitRollMode.TryRead(catalog, use.TraitId, out var component))
                    return Fail("mastery-effect-unresolved", "Current canonical roll-mode effect required.");
                var window = r.Kind switch
                {
                    NativeEquipmentTimedUseKind.Attack => NativeTraitRollWindow.Attack,
                    NativeEquipmentTimedUseKind.AbilityCheck => NativeTraitRollWindow.AbilityCheck,
                    _ => NativeTraitRollWindow.SavingThrow
                };
                if (component.Matches(window, r.Ability, r.AttackTargetId, r.HoldingId,
                        o.RestrictedTargetId, focus ? use.HoldingId : null))
                {
                    advantage |= component.Mode == NativeRollMode.Advantage;
                    disadvantage |= component.Mode == NativeRollMode.Disadvantage;
                    consumed.Add(t.Id);
                }
            }
            else if (suppression && r.Kind == NativeEquipmentTimedUseKind.MovementDeparture &&
                r.Departure is { Cause: NativeCombatMovementCause.OwnMovementOrAction } moved &&
                moved.VacatedFootprintIds.Contains(o.ReleaseFootprintId!, StringComparer.Ordinal))
                consumed.Add(t.Id);
            else if (r.Kind == NativeEquipmentTimedUseKind.Attack && suppression)
            {
                disadvantage = true;
                consumed.Add(t.Id);
            }
        }
        // The shared component receiver preserves subtraction before multiplication.
        return new("resolved", advantage, disadvantage,
            r.ApplicableSpeed is decimal speed ? NativeMovementSpeedTrait.Apply(speed, speedComponents) : null,
            Array.AsReadOnly(consumed.ToArray()), Array.AsReadOnly(expired.ToArray()),
            ReactionsPrevented: reactionsPrevented, VoluntaryMovementPrevented: movementPrevented);
    }
}
